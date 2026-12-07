namespace ParkRegistry;

internal sealed class MainForm : Form
{
    private readonly RegistryClient client;
    private readonly SessionUser user;
    private readonly TextBox number;
    private readonly ComboBox type;
    private readonly ComboBox place;
    private readonly ComboBox status;
    private readonly DataGridView grid;
    private readonly Label count;
    private readonly Label notice;
    private readonly Label pageLabel;
    private readonly Button previous;
    private readonly Button next;
    private readonly Button details;
    private readonly Button edit;
    private readonly Button create;
    private readonly Font numberFont = Ui.Font(10, FontStyle.Bold);
    private Catalogs? catalogs;
    private int page = 1;
    private bool inFlight;

    private EquipmentRow? Selection => grid.CurrentRow?.Tag as EquipmentRow;
    private bool IsAdmin => user.Role == Roles.Admin;

    public MainForm(RegistryClient client, SessionUser user)
    {
        this.client = client;
        this.user = user;
        Ui.Dialog(this, "Реестр оборудования · Модуль учёта парка", 1044, 594, main: true);
        var top = Ui.Header(this, "Реестр оборудования", "Технический и серверный парк");
        var role = Ui.Label(top, user.RoleName, 688, 25, 207, 32, 11, true, Ui.White);
        role.TextAlign = ContentAlignment.MiddleRight;
        role.BringToFront();
        var logout = Ui.Button(top, "Выйти", 916, 25, 100, 34);
        logout.BringToFront();
        logout.Click += async (_, _) => await Run(async () =>
        {
            await client.Logout();
            DialogResult = DialogResult.Retry;
        });

        var filters = Ui.Panel(this, Ui.White, 24, 107, 996, 105);
        Ui.Label(filters, "Инвентарный номер", 16, 11, 191, 23, 9.5f, true);
        number = Ui.Box(filters, 16, 36, 187, 32);
        number.PlaceholderText = "Например, SRV-0042";
        Ui.Label(filters, "Тип", 219, 11, 161, 23, 9.5f, true);
        type = Ui.Choice(filters, 219, 36, 161);
        Ui.Label(filters, "Место", 396, 11, 204, 23, 9.5f, true);
        place = Ui.Choice(filters, 396, 36, 204);
        Ui.Label(filters, "Статус", 616, 11, 158, 23, 9.5f, true);
        status = Ui.Choice(filters, 616, 36, 158);
        var search = Ui.Button(filters, "Найти", 795, 35, 86, 31, true);
        var reset = Ui.Button(filters, "Сбросить", 890, 35, 88, 31);
        notice = Ui.Label(filters, "", 16, 75, 956, 22, 9, false, Ui.Error);
        AcceptButton = search;

        count = Ui.Label(this, "", 26, 222, 279, 31, 11, true);
        create = Ui.Button(this, "Добавить", 405, 224, 102, 31, true);
        edit = Ui.Button(this, "Изменить", 514, 224, 103, 31);
        details = Ui.Button(this, "Открыть карточку", 624, 224, 142, 31);
        var guide = Ui.Button(this, "Справочники", 773, 224, 117, 31);
        var report = Ui.Button(this, "Сводка", 897, 224, 123, 31);
        create.Visible = edit.Visible = guide.Visible = IsAdmin;
        report.Visible = user.Role is Roles.Admin or Roles.Manager;
        grid = Ui.Grid(this, 24, 265, 996, 290, ("Инвентарный номер", 166), ("Модель", 221),
            ("Тип", 220), ("Место", 130), ("Статус", 210));
        previous = Ui.Button(this, "‹", 833, 561, 40, 27);
        pageLabel = Ui.Label(this, "", 878, 560, 98, 29, 9.5f, true);
        pageLabel.TextAlign = ContentAlignment.MiddleCenter;
        next = Ui.Button(this, "›", 980, 561, 40, 27);

        search.Click += async (_, _) => await Run(async () => { page = 1; await Search(); });
        reset.Click += async (_, _) => await Run(async () =>
        {
            number.Clear();
            type.SelectedIndex = place.SelectedIndex = status.SelectedIndex = 0;
            page = 1;
            await Search();
        });
        previous.Click += async (_, _) => await Run(async () => { page--; await Search(); });
        next.Click += async (_, _) => await Run(async () => { page++; await Search(); });
        create.Click += async (_, _) => await Run(async () => await Edit(null));
        edit.Click += async (_, _) => await Run(async () => { if (Selection is { } row) await Edit(row); });
        details.Click += async (_, _) => await Run(OpenCard);
        grid.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0) await Run(OpenCard); };
        grid.SelectionChanged += (_, _) => UpdateCommands();
        guide.Click += async (_, _) => await Run(async () =>
        {
            using var form = new CatalogForm(client, catalogs!);
            form.ShowDialog(this);
            UseCatalogs(await client.Catalogs());
            await Search();
        });
        report.Click += async (_, _) => await Run(async () =>
        {
            var filter = Ui.Selected(place);
            var result = await client.Report(filter);
            using var form = new SummaryForm(client, catalogs!.Locations, filter, result);
            form.ShowDialog(this);
        });
        Shown += async (_, _) =>
        {
            if (catalogs is not null)
                return;
            await Run(async () =>
            {
                UseCatalogs(await client.Catalogs());
                await Search();
            });
        };
        UpdateCommands();
    }

    public void UseCatalogs(Catalogs value)
    {
        catalogs = value;
        Ui.Options(type, value.EquipmentTypes, Ui.Selected(type), "Все типы");
        Ui.Options(place, value.Locations, Ui.Selected(place), "Все места");
        Ui.Options(status, value.Statuses, Ui.Selected(status), "Все статусы");
    }

    public void Display(EquipmentPage result, int? selected = null)
    {
        grid.Rows.Clear();
        foreach (var item in result.Items)
        {
            int idx = grid.Rows.Add(item.Number, item.Model, item.Type, item.Location, item.Status);
            var row = grid.Rows[idx];
            row.Tag = item;
            row.Cells[0].Style.Font = numberFont;
            row.Cells[4].Style.ForeColor = item.StatusCode switch
            {
                "ACTIVE" => Ui.Accent,
                "REPAIR" => Color.FromArgb(130, 77, 12),
                _ => Ui.Muted
            };
        }
        var current = grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => (r.Tag as EquipmentRow)?.Id == selected);
        if (current is not null)
            grid.CurrentCell = current.Cells[0];
        count.Text = $"Найдено записей: {result.Total}";
        page = result.Page;
        var pages = Math.Max(1, (result.Total + result.PageSize - 1) / result.PageSize);
        pageLabel.Text = $"{page} / {pages}";
        previous.Enabled = page > 1;
        next.Enabled = page < pages;
        UpdateCommands();
    }

    private void UpdateCommands()
    {
        details.Enabled = Selection is not null;
        edit.Enabled = Selection is not null && IsAdmin;
    }

    private async Task Search(int? selected = null)
    {
        if (catalogs is null)
            return;
        var result = await client.List(number.Text, Ui.Selected(type), Ui.Selected(place), Ui.Selected(status), page);
        Display(result, selected);
    }

    private async Task Edit(EquipmentRow? source)
    {
        if (catalogs is null)
            return;
        using var form = new EquipmentEditor(client, catalogs, source);
        if (form.ShowDialog(this) != DialogResult.OK)
            return;
        await Search(form.SavedId);
        if (!grid.Rows.Cast<DataGridViewRow>().Any(r => (r.Tag as EquipmentRow)?.Id == form.SavedId))
            Ui.Info(this, "Карточка сохранена. Проверьте поисковый запрос, фильтры и страницу списка.");
    }

    private async Task OpenCard()
    {
        if (Selection is not { } row)
            return;
        var card = await client.Details(row.Id);
        using var detail = new DetailForm(client, user, card);
        detail.ShowDialog(this);
        await Search(row.Id);
    }

    private async Task Run(Func<Task> action)
    {
        if (inFlight)
            return;
        inFlight = true;
        notice.Text = "";
        try { await action(); }
        catch (RuleException ex) when (ex.Code == 401)
        {
            Ui.Info(this, "Сеанс завершён. Войдите снова.");
            DialogResult = DialogResult.Retry;
        }
        catch (Exception ex) { notice.Text = Ui.Explain(ex); }
        finally { inFlight = false; }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            numberFont.Dispose();
    }
}
