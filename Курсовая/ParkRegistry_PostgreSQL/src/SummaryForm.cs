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
        generated = Ui.Label(this, "", 26, 428, 451, 24, 9.5f, false, Ui.Muted);
        generated.AutoEllipsis = true;
        var export = Ui.Button(this, "Сохранить в Word…", 488, 427, 157, 31);
        var close = Ui.Button(this, "Закрыть", 655, 427, 91, 31);
        close.DialogResult = DialogResult.Cancel;
        CancelButton = close;
        AcceptButton = refresh;
        Display(summary);
        var displayedFilter = filter;
        void UpdateExport() => export.Enabled = refresh.Enabled && Ui.Selected(location) == displayedFilter;
        UpdateExport();
        location.SelectedIndexChanged += (_, _) => UpdateExport();
        refresh.Click += async (_, _) =>
        {
            var selected = Ui.Selected(location);
            refresh.Enabled = location.Enabled = export.Enabled = false;
            message.ForeColor = Ui.Error;
            message.Text = "";
            try
            {
                var result = await client.Report(selected);
                Display(result);
                summary = result;
                displayedFilter = selected;
            }
            catch (Exception ex) { message.Text = Ui.Explain(ex); }
            finally
            {
                refresh.Enabled = location.Enabled = true;
                UpdateExport();
            }
        };
        export.Click += (_, _) => SaveReport(summary);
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

    private void SaveReport(Summary report)
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Сохранить сводку по оборудованию",
            Filter = "Документ Word (*.docx)|*.docx",
            DefaultExt = "docx",
            FileName = $"Сводка по оборудованию {report.When.ToLocalTime():yyyy-MM-dd}.docx",
            RestoreDirectory = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            SummaryWordExport.Save(dialog.FileName, report);
            message.ForeColor = Ui.Accent;
            message.Text = "Отчёт сохранён в Word.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            message.ForeColor = Ui.Error;
            message.Text = "Не удалось сохранить отчёт. Проверьте папку и закройте файл, если он открыт.";
        }
    }
}
