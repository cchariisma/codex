namespace ParkRegistry;

internal sealed class LoginForm : Form
{
    private readonly TextBox login;
    private readonly TextBox password;
    private readonly Label message;
    private readonly Button submit;
    public SessionUser? User { get; private set; }

    public LoginForm(RegistryClient client)
    {
        Ui.Dialog(this, "Вход · Модуль учёта парка", 592, 419, main: true);
        var header = Ui.Panel(this, Ui.Ink, 0, 0, 592, 108);
        Ui.Label(header, "Модуль учёта парка", 28, 20, 536, 37, 22, true, Ui.White);
        Ui.Label(header, "ГБУ ЯО «Электронный регион»", 29, 63, 536, 25, 10.5f, false, Color.FromArgb(200, 220, 228));
        var panel = Ui.Panel(this, Ui.White, 24, 126, 544, 269);
        Ui.Label(panel, "Вход в систему", 24, 10, 500, 35, 16, true);
        Ui.Label(panel, "Логин", 24, 54, 490, 20, 9.5f, true);
        login = Ui.Box(panel, 24, 78, 496, 32);
        login.AccessibleName = "Логин";
        Ui.Label(panel, "Пароль", 24, 114, 490, 20, 9.5f, true);
        password = Ui.Box(panel, 24, 138, 496, 128);
        password.AccessibleName = "Пароль";
        password.UseSystemPasswordChar = true;
        var check = Ui.Button(panel, "Проверить подключение к БД", 24, 184, 244, 33);
        submit = Ui.Button(panel, "Войти", 280, 184, 240, 33, true);
        message = Ui.Label(panel, "", 24, 222, 496, 38, 9, false, Ui.Error);
        AcceptButton = submit;

        async Task Run(Func<Task> action, string pending)
        {
            submit.Enabled = check.Enabled = false;
            message.ForeColor = Ui.Muted;
            message.Text = pending;
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                message.ForeColor = Ui.Error;
                message.Text = Ui.Explain(ex);
                if (ex is RuleException { Code: 401 })
                {
                    password.SelectAll();
                    password.Focus();
                }
            }
            finally
            {
                submit.Enabled = check.Enabled = true;
            }
        }

        submit.Click += async (_, _) => await Run(async () =>
        {
            User = await client.Login(login.Text, password.Text);
            password.Clear();
            DialogResult = DialogResult.OK;
        }, "Выполняется вход…");
        check.Click += async (_, _) => await Run(async () =>
        {
            await client.CheckDatabaseConnection();
            message.ForeColor = Ui.Accent;
            message.Text = "Подключение к базе данных успешно.";
        }, "Проверяется подключение…");
        Shown += (_, _) => login.Focus();
    }

    public void ShowSampleFields()
    {
        login.Text = "admin";
        password.Text = RegistryStore.DemoPassword;
    }
}
