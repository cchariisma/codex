namespace ParkRegistry;

internal sealed class EquipmentEditor : Form
{
    private readonly TextBox number;
    private readonly TextBox serial;
    private readonly ComboBox model;
    private readonly ComboBox place;
    private readonly ComboBox status;
    private readonly DateTimePicker commissioned;
    private EquipmentRow? original;
    public int SavedId { get; private set; }

    public EquipmentEditor(RegistryClient client, Catalogs catalogs, EquipmentRow? source)
    {
        original = source;
        var title = source is null ? "Новое оборудование" : "Редактирование карточки";
        Ui.Dialog(this, title, 626, 406);
        Ui.Header(this, title, source?.Number, 79);
        var panel = Ui.Panel(this, Ui.White, 22, 97, 582, 221);
        Ui.Label(panel, "Инвентарный номер *", 16, 8, 262, 25, 10, true);
        number = Ui.Box(panel, 16, 34, 262, 32);
        Ui.Label(panel, "Модель *", 300, 8, 265, 25, 10, true);
        model = Ui.Choice(panel, 300, 34, 263);
        Ui.Label(panel, "Место *", 16, 75, 262, 25, 10, true);
        place = Ui.Choice(panel, 16, 101, 262);
        Ui.Label(panel, "Статус *", 300, 75, 263, 25, 10, true);
        status = Ui.Choice(panel, 300, 101, 263);
        Ui.Label(panel, "Серийный номер", 16, 144, 262, 25, 10, true);
        serial = Ui.Box(panel, 16, 170, 262, 80);
        Ui.Label(panel, "Дата ввода", 300, 144, 263, 25, 10, true);
        commissioned = Ui.Put(panel, new DateTimePicker
        {
            Format = DateTimePickerFormat.Short, ShowCheckBox = true
        }, 300, 170, 263, 29);
        var message = Ui.Label(this, "", 23, 321, 579, 32, 9.5f, false, Ui.Error);
        var refresh = Ui.Button(this, "Загрузить заново", 23, 359, 150, 31);
        refresh.Visible = source is not null;
        var save = Ui.Button(this, "Сохранить", 370, 359, 113, 31, true);
        var cancel = Ui.Button(this, "Отмена", 490, 359, 113, 31);
        cancel.DialogResult = DialogResult.Cancel;
        CancelButton = cancel;
        AcceptButton = save;

        void SetFields(EquipmentRow? row)
        {
            number.Text = row?.Number ?? "";
            serial.Text = row?.Serial ?? "";
            Ui.Options(model, catalogs.Models, row?.ModelId, "Выберите модель");
            Ui.Options(place, catalogs.Locations, row?.LocationId, "Выберите место");
            Ui.Options(status, catalogs.Statuses, row?.StatusId, "Выберите статус");
            commissioned.Value = row?.CommissionedOn?.ToDateTime(TimeOnly.MinValue) ?? DateTime.Today;
            commissioned.Checked = row?.CommissionedOn is not null;
        }

        SetFields(source);
        save.Click += async (_, _) =>
        {
            save.Enabled = refresh.Enabled = false;
            message.Text = "";
            try
            {
                var input = new EquipmentInput(number.Text, Ui.Selected(model) ?? 0, Ui.Selected(place) ?? 0,
                    Ui.Selected(status) ?? 0, serial.Text, commissioned.Checked ? DateOnly.FromDateTime(commissioned.Value) : null,
                    original?.Version);
                var answer = original is null ? await client.Create(input) : await client.Update(original.Id, input);
                SavedId = answer.Id;
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { message.Text = Ui.Explain(ex); }
            finally { save.Enabled = refresh.Enabled = true; }
        };
        refresh.Click += async (_, _) =>
        {
            if (original is null)
                return;
            save.Enabled = refresh.Enabled = false;
            message.Text = "";
            try
            {
                original = (await client.Details(original.Id)).Card;
                SetFields(original);
            }
            catch (Exception ex) { message.Text = Ui.Explain(ex); }
            finally { save.Enabled = refresh.Enabled = true; }
        };
    }
}

internal sealed class CatalogForm : Form
{
    private sealed record Kind(string Resource, string Title, string? ParentLabel = null, bool Code = false, bool Brand = false)
    {
        public override string ToString() => Title;
    }

    public CatalogForm(RegistryClient client, Catalogs catalogs)
    {
        Ui.Dialog(this, "Пополнение справочников", 570, 418);
        Ui.Header(this, "Пополнение справочников", "К записи можно привязать оборудование или комплектующую.");
        var body = Ui.Panel(this, Ui.White, 22, 105, 526, 236);
        Ui.Label(body, "Справочник", 17, 7, 485, 21, 10, true);
        var kind = Ui.Choice(body, 17, 31, 489);
        kind.Items.AddRange([
            new Kind("equipment-type", "Тип оборудования"),
            new Kind("equipment-model", "Модель оборудования", "Тип оборудования", Brand: true),
            new Kind("location", "Место размещения", Code: true),
            new Kind("status", "Статус оборудования", Code: true),
            new Kind("component-type", "Тип комплектующей"),
            new Kind("component-model", "Модель комплектующей", "Тип комплектующей", Brand: true),
            new Kind("component", "Экземпляр комплектующей", "Модель комплектующей")
        ]);
        var nameLabel = Ui.Label(body, "Название", 17, 65, 489, 21, 10, true);
        var name = Ui.Box(body, 17, 90, 489, 100);
        var codeLabel = Ui.Label(body, "Код", 17, 125, 220, 22, 10, true);
        var code = Ui.Box(body, 17, 151, 218, 32);
        var brandLabel = Ui.Label(body, "Производитель", 17, 125, 220, 22, 10, true);
        var brand = Ui.Box(body, 17, 151, 218, 80);
        var parentLabel = Ui.Label(body, "", 250, 125, 256, 22, 10, true);
        var parent = Ui.Choice(body, 250, 151, 256);
        var message = Ui.Label(body, "", 17, 194, 489, 26, 9.5f, false, Ui.Error);
        var close = Ui.Button(this, "Закрыть", 432, 363, 116, 34);
        close.DialogResult = DialogResult.Cancel;
        CancelButton = close;
        var add = Ui.Button(this, "Добавить", 304, 363, 118, 34, true);
        AcceptButton = add;

        void SetKind()
        {
            if (kind.SelectedItem is not Kind item)
                return;
            nameLabel.Text = item.Resource == "component" ? "Серийный номер, если известен" : "Название";
            codeLabel.Visible = code.Visible = item.Code;
            brandLabel.Visible = brand.Visible = item.Brand;
            parentLabel.Visible = parent.Visible = item.ParentLabel is not null;
            parentLabel.Text = item.ParentLabel ?? "";
            var options = item.Resource switch
            {
                "equipment-model" => catalogs.EquipmentTypes,
                "component-model" => catalogs.ComponentTypes,
                "component" => catalogs.ComponentModels,
                _ => []
            };
            Ui.Options(parent, options, none: "Выберите значение");
        }

        kind.SelectedIndexChanged += (_, _) => { message.Text = ""; SetKind(); };
        kind.SelectedIndex = 0;
        add.Click += async (_, _) =>
        {
            if (kind.SelectedItem is not Kind item)
                return;
            add.Enabled = kind.Enabled = false;
            try
            {
                await client.AddCatalog(item.Resource, new CatalogInput(name.Text, code.Text, brand.Text,
                    Ui.Selected(parent), name.Text));
                catalogs = await client.Catalogs();
                SetKind();
                name.Clear();
                code.Clear();
                brand.Clear();
                message.ForeColor = Ui.Accent;
                message.Text = "Запись добавлена.";
                name.Focus();
            }
            catch (Exception ex)
            {
                message.ForeColor = Ui.Error;
                message.Text = Ui.Explain(ex);
            }
            finally { add.Enabled = kind.Enabled = true; }
        };
    }
}
