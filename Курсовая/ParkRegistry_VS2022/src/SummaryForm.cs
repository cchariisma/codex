namespace ParkRegistry;

internal sealed class SummaryForm : Form
{
    private readonly DataGridView grid;
    private readonly Label count;
    private readonly Label generated;
    private readonly Label message;
    private readonly ComboBox location;

    public SummaryForm(RegistryClient client, IEnumerable<Option> locations, int? filter, Summary summary)
    {
        Ui.Dialog(this, "Сводка по оборудованию", 770, 480);
        Ui.Header(this, "Сводка по оборудованию", "Количество карточек по типам и статусам");
        var bar = Ui.Panel(this, Ui.White, 24, 106, 722, 91);
        Ui.Label(bar, "Место размещения", 16, 9, 310, 23, 9.5f, true);
        location = Ui.Choice(bar, 16, 32, 290);
        Ui.Options(location, locations, filter, "Все места");
        var refresh = Ui.Button(bar, "Сформировать", 322, 30, 125, 31, true);
        count = Ui.Label(bar, "", 473, 24, 225, 43, 13.5f, true, Ui.Accent);
        count.TextAlign = ContentAlignment.MiddleRight;
        message = Ui.Label(bar, "", 16, 63, 690, 21, 9, false, Ui.Error);
        grid = Ui.Grid(this, 24, 214, 722, 202, ("Тип оборудования", 300), ("Статус", 277), ("Количество", 130));
        generated = Ui.Label(this, "", 26, 428, 620, 24, 9.5f, false, Ui.Muted);
        var close = Ui.Button(this, "Закрыть", 655, 427, 91, 31);
        close.DialogResult = DialogResult.Cancel;
        CancelButton = close;
        AcceptButton = refresh;
        Display(summary);
        refresh.Click += async (_, _) =>
        {
            refresh.Enabled = false;
            message.Text = "";
            try { Display(await client.Report(Ui.Selected(location))); }
            catch (Exception ex) { message.Text = Ui.Explain(ex); }
            finally { refresh.Enabled = true; }
        };
    }

    private void Display(Summary value)
    {
        grid.Rows.Clear();
        foreach (var item in value.Groups)
            grid.Rows.Add(item.Type, item.Status, item.Count);
        grid.ClearSelection();
        count.Text = $"Всего устройств: {value.Total}";
        generated.Text = $"Сформировано {Ui.Local(value.When)} · {value.Location}";
    }
}
