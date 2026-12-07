namespace ParkRegistry;

internal sealed class DetailForm : Form
{
    private readonly RegistryClient client;
    private readonly SessionUser user;
    private readonly DataGridView installations;
    private readonly DataGridView journal;
    private readonly Label info;
    private readonly Label message;
    private readonly DateTimePicker date;
    private readonly Button add;
    private readonly Button replace;
    private readonly Button remove;
    private readonly Button maintenance;
    private EquipmentDetails value;
    private bool inFlight;
    private bool past;

    public DetailForm(RegistryClient client, SessionUser user, EquipmentDetails value)
    {
        this.client = client;
        this.user = user;
        this.value = value;
        Ui.Dialog(this, "Карточка оборудования", 946, 560);
        var header = Ui.Header(this, value.Card.Number, null);
        info = Ui.Label(header, "", 26, 48, 894, 25, 10, false, Color.FromArgb(201, 220, 229));
        var tabs = Ui.Put(this, new TabControl(), 23, 105, 900, 363);
        var componentsTab = new TabPage("Состав") { BackColor = Ui.White };
        var eventsTab = new TabPage("Журнал работ и изменений") { BackColor = Ui.White };
        tabs.TabPages.AddRange([componentsTab, eventsTab]);
        date = Ui.Put(componentsTab, new DateTimePicker
        {
            Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy HH:mm:ss", Width = 205,
            MaxDate = new DateTime(9998, 12, 31)
        }, 135, 14, 205, 26);
        Ui.Label(componentsTab, "Состав на дату", 10, 13, 119, 26, 9.5f, true);
        var historical = Ui.Button(componentsTab, "Показать на дату", 352, 11, 140, 30);
        var current = Ui.Button(componentsTab, "Текущий состав", 504, 11, 137, 30);
        installations = Ui.Grid(componentsTab, 10, 54, 870, 240, ("Позиция", 123), ("Тип", 172),
            ("Модель", 221), ("Серийный номер", 136), ("Установлено", 185));
        journal = Ui.Grid(eventsTab, 10, 10, 870, 283, ("Время", 153), ("Операция", 135), ("Автор", 149), ("Описание", 405));
        journal.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        journal.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        message = Ui.Label(this, "", 24, 474, 898, 27, 9.5f, false, Ui.Error);
        add = Ui.Button(this, "Установить", 24, 510, 104, 32);
        replace = Ui.Button(this, "Заменить", 138, 510, 100, 32, true);
        remove = Ui.Button(this, "Снять", 248, 510, 91, 32);
        maintenance = Ui.Button(this, "Записать работу", 349, 510, 139, 32);
        add.Visible = replace.Visible = remove.Visible = maintenance.Visible = user.Role == Roles.Engineer;
        var close = Ui.Button(this, "Закрыть", 822, 510, 100, 32);
        close.DialogResult = DialogResult.Cancel;
        CancelButton = close;

        historical.Click += async (_, _) => await Run(async () => await LoadCard(date.Value));
        current.Click += async (_, _) => await Run(async () => await LoadCard(null));
        installations.SelectionChanged += (_, _) => UpdateCommands();
        add.Click += async (_, _) => await Run(async () => await Modify("components"));
        replace.Click += async (_, _) => await Run(async () => await Modify("component-replacements"));
        remove.Click += async (_, _) => await Run(async () => await Modify("component-removals"));
        maintenance.Click += async (_, _) => await Run(async () => await Modify("maintenance"));
        Display();
    }

    private InstallationRow? Selected => installations.CurrentRow?.Tag as InstallationRow;

    private void Display()
    {
        var card = value.Card;
        info.Text = $"{card.Model}   ·   {card.Type}   ·   {card.Location}   ·   {card.Status}";
        installations.Rows.Clear();
        foreach (var item in value.Installations)
            installations.Rows[installations.Rows.Add(item.Slot, item.Type, item.Model, item.Serial ?? "—", Ui.Local(item.InstalledAt))].Tag = item;
        journal.Rows.Clear();
        foreach (var item in value.Journal)
            journal.Rows.Add(Ui.Local(item.When), EventLabel(item.Kind), item.Author, item.Description);
        UpdateCommands();
    }

    private void UpdateCommands()
    {
        var canChange = !past && user.Role == Roles.Engineer && value.Card.StatusCode != "RETIRED";
        add.Enabled = maintenance.Enabled = canChange;
        replace.Enabled = remove.Enabled = canChange && Selected is not null;
    }

    private async Task LoadCard(DateTime? at)
    {
        value = await client.Details(value.Card.Id, at);
        past = at.HasValue;
        Display();
        message.ForeColor = Ui.Muted;
        message.Text = past ? $"Установленные комплектующие на {at:dd.MM.yyyy HH:mm:ss}" : "";
    }

    private async Task Modify(string operation)
    {
        var installed = Selected;
        var isRemoval = operation == "component-removals";
        var isReplace = operation == "component-replacements";
        var isMaintenance = operation == "maintenance";
        if ((isRemoval || isReplace) && installed is null)
            return;

        ComponentInput input;
        if (isRemoval)
        {
            if (MessageBox.Show(this, $"Завершить установку в позиции {installed!.Slot}?",
                "Снятие комплектующей", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                return;
            input = new(value.Card.Version, installed.Slot, installed.ComponentId);
        }
        else
        {
            var choices = isMaintenance ? [] : await client.Available();
            using var editor = new OperationDialog(value.Card.Version, choices, isReplace ? installed : null, isMaintenance);
            if (editor.ShowDialog(this) != DialogResult.OK)
                return;
            input = editor.Input;
        }
        try
        {
            await client.Change(value.Card.Id, operation, input);
        }
        catch (RuleException ex) when (ex.Code == 409)
        {
            await LoadCard(null);
            throw;
        }
        await LoadCard(null);
        message.ForeColor = Ui.Accent;
        message.Text = "Изменение сохранено.";
    }

    private async Task Run(Func<Task> action)
    {
        if (inFlight)
            return;
        inFlight = true;
        message.Text = "";
        try { await action(); }
        catch (Exception ex)
        {
            message.ForeColor = Ui.Error;
            message.Text = Ui.Explain(ex);
        }
        finally { inFlight = false; }
    }

    private static string EventLabel(string kind) => kind switch
    {
        "created" => "Регистрация", "updated" => "Карточка", "installed" => "Установка",
        "removed" => "Снятие", "replaced" => "Замена", "maintenance" => "Обслуживание", _ => kind
    };
}

internal sealed class OperationDialog : Form
{
    public ComponentInput Input { get; private set; } = null!;

    public OperationDialog(string version, IEnumerable<Option> available, InstallationRow? current, bool maintenance)
    {
        var title = maintenance ? "Запись об обслуживании" : current is null ? "Установка комплектующей" : "Замена комплектующей";
        Ui.Dialog(this, title, 554, 319);
        Ui.Header(this, title, current is null ? null : $"Позиция {current.Slot} · {current.Model}");
        var body = Ui.Panel(this, Ui.White, 21, 105, 512, 134);
        TextBox? description = null;
        TextBox? slot = null;
        ComboBox? component = null;
        if (maintenance)
        {
            Ui.Label(body, "Что было сделано", 15, 8, 480, 26, 10, true);
            description = Ui.Box(body, 15, 37, 482, 500);
            description.Multiline = true;
            description.Height = 81;
        }
        else
        {
            Ui.Label(body, "Позиция", 15, 8, 480, 23, 10, true);
            slot = Ui.Box(body, 15, 33, 482, 15);
            slot.PlaceholderText = "Например, BAY-03";
            slot.Text = current?.Slot ?? "";
            slot.ReadOnly = current is not null;
            Ui.Label(body, "Доступная комплектующая", 15, 66, 480, 23, 10, true);
            component = Ui.Choice(body, 15, 92, 482);
            Ui.Options(component, available, none: "Выберите экземпляр");
        }
        var problem = Ui.Label(this, "", 22, 242, 503, 26, 9.5f, false, Ui.Error);
        var ok = Ui.Button(this, "Сохранить", 301, 273, 113, 30, true);
        var cancel = Ui.Button(this, "Отмена", 421, 273, 112, 30);
        cancel.DialogResult = DialogResult.Cancel;
        CancelButton = cancel;
        AcceptButton = ok;
        ok.Click += (_, _) =>
        {
            if (maintenance && string.IsNullOrWhiteSpace(description?.Text))
            {
                problem.Text = "Заполните описание работы.";
                return;
            }
            var selected = component is not null ? Ui.Selected(component) : null;
            if (!maintenance && (selected is null || string.IsNullOrWhiteSpace(slot?.Text)))
            {
                problem.Text = "Укажите позицию и выберите комплектующую.";
                return;
            }
            Input = new(version, slot?.Text, current?.ComponentId, selected, description?.Text);
            DialogResult = DialogResult.OK;
        };
    }
}
