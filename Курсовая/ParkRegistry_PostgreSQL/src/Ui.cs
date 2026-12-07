namespace ParkRegistry;

internal static class Ui
{
    public static readonly Color Ink = Color.FromArgb(21, 37, 58);
    public static readonly Color Muted = Color.FromArgb(75, 91, 110);
    public static readonly Color Background = Color.FromArgb(242, 245, 249);
    public static readonly Color White = Color.White;
    public static readonly Color Line = Color.FromArgb(215, 223, 232);
    public static readonly Color Accent = Color.FromArgb(9, 100, 103);
    public static readonly Color Soft = Color.FromArgb(223, 244, 241);
    public static readonly Color Error = Color.FromArgb(148, 35, 39);

    public static Font Font(float size, FontStyle style = FontStyle.Regular) => new("Segoe UI", size, style);

    public static void Dialog(Form form, string name, int width, int height, bool main = false)
    {
        form.Text = name;
        form.Font = Font(10);
        form.ForeColor = Ink;
        form.BackColor = Background;
        form.ClientSize = new Size(width, height);
        form.StartPosition = main ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
        form.FormBorderStyle = FormBorderStyle.FixedSingle;
        form.MaximizeBox = false;
        form.MinimizeBox = main;
        form.ShowIcon = false;
        form.AutoScaleMode = AutoScaleMode.Dpi;
        form.AutoScaleDimensions = new SizeF(96, 96);
    }

    public static T Put<T>(Control parent, T control, int x, int y, int width, int height) where T : Control
    {
        control.SetBounds(x, y, width, height);
        parent.Controls.Add(control);
        return control;
    }

    public static Label Label(Control parent, string text, int x, int y, int width, int height,
        float size = 10, bool bold = false, Color? color = null) =>
        Put(parent, new Label
        {
            Text = text, AutoSize = false, ForeColor = color ?? Ink,
            Font = Font(size, bold ? FontStyle.Bold : FontStyle.Regular),
            TextAlign = ContentAlignment.MiddleLeft
        }, x, y, width, height);

    public static Panel Panel(Control parent, Color back, int x, int y, int width, int height) =>
        Put(parent, new Panel { BackColor = back }, x, y, width, height);

    public static Panel Header(Form form, string title, string? detail = null, int height = 88)
    {
        var top = Panel(form, Ink, 0, 0, form.ClientSize.Width, height);
        Label(top, title, 26, 13, form.ClientSize.Width - 52, 33, 20, true, White);
        if (detail is not null)
            Label(top, detail, 27, 49, form.ClientSize.Width - 54, 25, 10, false, Color.FromArgb(201, 220, 229));
        return top;
    }

    public static Button Button(Control parent, string text, int x, int y, int width, int height, bool primary = false)
    {
        var b = new Button
        {
            Text = text, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, UseVisualStyleBackColor = false,
            BackColor = primary ? Accent : White, ForeColor = primary ? White : Ink,
            Font = Font(9.4f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleCenter
        };
        b.FlatAppearance.BorderColor = primary ? Accent : Line;
        return Put(parent, b, x, y, width, height);
    }

    public static TextBox Box(Control parent, int x, int y, int width, int length) =>
        Put(parent, new TextBox { MaxLength = length, BorderStyle = BorderStyle.FixedSingle, Font = Font(11) }, x, y, width, 29);

    public static ComboBox Choice(Control parent, int x, int y, int width) =>
        Put(parent, new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Standard,
            Font = Font(10), IntegralHeight = false, MaxDropDownItems = 12
        }, x, y, width, 29);

    public static void Options(ComboBox target, IEnumerable<Option> source, int? selected = null, string? none = null)
    {
        target.BeginUpdate();
        target.Items.Clear();
        if (none is not null)
            target.Items.Add(new Option(0, none));
        foreach (var item in source)
            target.Items.Add(item);
        var match = target.Items.Cast<Option>().FirstOrDefault(option => option.Id == selected);
        if (match is not null)
            target.SelectedItem = match;
        else
            target.SelectedIndex = target.Items.Count == 0 ? -1 : 0;
        target.EndUpdate();
    }

    public static int? Selected(ComboBox combo) => combo.SelectedItem is Option { Id: > 0 } opt ? opt.Id : null;

    public static DataGridView Grid(Control parent, int x, int y, int width, int height, params (string Title, int Width)[] columns)
    {
        var grid = new DataGridView
        {
            ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false, AllowUserToResizeColumns = false, AllowUserToOrderColumns = false,
            RowHeadersVisible = false, BorderStyle = BorderStyle.None, BackgroundColor = White,
            GridColor = Line, EnableHeadersVisualStyles = false, ColumnHeadersHeight = 38,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None, AutoGenerateColumns = false
        };
        grid.DefaultCellStyle = new DataGridViewCellStyle
        {
            Font = Font(10), ForeColor = Ink, BackColor = White, Padding = new Padding(9, 0, 7, 0),
            SelectionBackColor = Soft, SelectionForeColor = Ink, WrapMode = DataGridViewTriState.False
        };
        grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(248, 250, 253);
        grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            Font = Font(9.5f, FontStyle.Bold), BackColor = Color.FromArgb(230, 236, 243), ForeColor = Ink,
            SelectionBackColor = Color.FromArgb(230, 236, 243), SelectionForeColor = Ink,
            Padding = new Padding(9, 0, 7, 0)
        };
        grid.RowTemplate.Height = 36;
        foreach (var (title, cw) in columns)
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = title, Width = cw, SortMode = DataGridViewColumnSortMode.NotSortable
            });
        if (grid.Columns.Count > 0)
            grid.Columns[grid.Columns.Count - 1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        return Put(parent, grid, x, y, width, height);
    }

    public static string Explain(Exception ex) => ex switch
    {
        RuleException => ex.Message,
        HttpRequestException or TaskCanceledException => "Нет связи с модулем. Повторите попытку.",
        _ => "Не удалось выполнить операцию."
    };

    public static void Info(Control owner, string message) =>
        MessageBox.Show(owner, message, "Модуль учёта парка", MessageBoxButtons.OK, MessageBoxIcon.Information);

    public static string Local(DateTime utc) => utc.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss");
}
