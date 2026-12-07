namespace ParkRegistry;

internal sealed class LoginForm : Form
{
    private readonly TextBox login;
    private readonly TextBox password;
    private readonly Label message;
    private readonly Button submit;
    public SessionUser? User { get; private set; }

    public LoginForm(RegistryClient client, bool demo, string? engine = null)
    {
        Ui.Dialog(this, "Вход · Модуль учёта парка", 592, 419, main: true);
        var header = Ui.Panel(this, Ui.Ink, 0, 0, 592, 108);
        Ui.Label(header, "Модуль учёта парка", 28, 20, 536, 37, 22, true, Ui.White);
        Ui.Label(header, "ГБУ ЯО «Электронный регион»", 29, 63, 536, 25, 10.5f, false, Color.FromArgb(200, 220, 228));
        var panel = Ui.Panel(this, Ui.White, 24, 126, 544, 248);
        Ui.Label(panel, "Вход в систему", 24, 10, 500, 35, 16, true);
        Ui.Label(panel, "Логин", 24, 54, 490, 20, 9.5f, true);
        login = Ui.Box(panel, 24, 78, 496, 32);
        login.AccessibleName = "Логин";
        Ui.Label(panel, "Пароль", 24, 114, 490, 20, 9.5f, true);
        password = Ui.Box(panel, 24, 138, 496, 128);
        password.AccessibleName = "Пароль";
        password.UseSystemPasswordChar = true;
        message = Ui.Label(panel, "", 24, 171, 496, 23, 9, false, Ui.Error);
        submit = Ui.Button(panel, "Войти", 24, 201, 496, 33, true);
        AcceptButton = submit;
        if (demo)
            Ui.Label(this, engine is null ? "Демонстрационная база · учебные учётные записи" :
                $"Учебная база {engine}", 29, 380, 536, 25, 9, false, Ui.Muted);

        submit.Click += async (_, _) =>
        {
            submit.Enabled = false;
            message.Text = "";
            try
            {
                User = await client.Login(login.Text, password.Text);
                password.Clear();
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex)
            {
                message.Text = Ui.Explain(ex);
                password.SelectAll();
                password.Focus();
            }
            finally
            {
                submit.Enabled = true;
            }
        };
        Shown += (_, _) => login.Focus();
    }

    public void ShowSampleFields()
    {
        login.Text = "admin";
        password.Text = RegistryStore.DemoPassword;
    }
}
