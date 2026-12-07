using System.Drawing.Imaging;
using System.Globalization;

namespace ParkRegistry;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("ru-RU");

        if (args.Length == 2 && args[0] is "--self-test" or "--capture" or "--seed-postgres" or "--self-test-postgres")
        {
            var folder = Path.GetFullPath(args[1]);
            Directory.CreateDirectory(folder);
            try
            {
                switch (args[0])
                {
                    case "--capture":
                        Capture(folder);
                        break;
                    case "--seed-postgres":
                        var demoStore = new RegistryStore("", PostgresSettings.TestConnection());
                        demoStore.Initialize(prepareDemo: true);
                        break;
                    case "--self-test-postgres":
                        SelfTest.Run(folder, PostgresSettings.TestConnection()).GetAwaiter().GetResult();
                        break;
                    default:
                        SelfTest.Run(folder).GetAwaiter().GetResult();
                        break;
                }
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(folder, "error.txt"), ex.ToString());
                return 1;
            }
        }

        ApplicationConfiguration.Initialize();
        try
        {
            var server = PostgresSettings.ReadConnection();
            var configuredFile = Environment.GetEnvironmentVariable("PARK_SQLITE_FILE");
            var databasePath = string.IsNullOrWhiteSpace(configuredFile)
                ? Path.Combine(AppContext.BaseDirectory, "data", "park.sqlite3") : configuredFile;
            var store = new RegistryStore(databasePath, server);
            store.Initialize(prepareDemo: server is null);
            using var api = RegistryApi.Start(store);
            while (true)
            {
                using var client = api.CreateClient();
                using var login = new LoginForm(client, demo: true, engine: server is null ? "SQLite" : "PostgreSQL");
                if (login.ShowDialog() != DialogResult.OK || login.User is null)
                    return 0;
                using var main = new MainForm(client, login.User);
                if (main.ShowDialog() != DialogResult.Retry)
                    return 0;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Модуль не запустился. Проверьте доступ к базе и её настройки.\n\n{ex.Message}",
                "Модуль учёта парка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    private static void Capture(string folder)
    {
        var db = Path.Combine(folder, "park.sqlite3");
        var store = new RegistryStore(db, null);
        store.Initialize(prepareDemo: true);
        using var api = RegistryApi.Start(store);
        using var client = api.CreateClient();
        var caller = client.Login("admin", RegistryStore.DemoPassword).GetAwaiter().GetResult();
        var catalogs = client.Catalogs().GetAwaiter().GetResult();
        var grid = client.List().GetAwaiter().GetResult();
        var firstServer = grid.Items.Single(x => x.Number == "SRV-0042");
        var property = catalogs.Locations.Single(x => x.Code == "A-01");
        var summary = client.Report(property.Id).GetAwaiter().GetResult();

        ApplicationConfiguration.Initialize();
        using var login = new LoginForm(client, demo: true);
        login.ShowSampleFields();
        CaptureForm(login, folder, "11-login.png");
        using var main = new MainForm(client, caller);
        main.UseCatalogs(catalogs);
        main.Display(grid, firstServer.Id);
        CaptureForm(main, folder, "12-registry.png");
        using var report = new SummaryForm(client, catalogs.Locations, property.Id, summary);
        CaptureForm(report, folder, "14-report.png");
    }

    private static void CaptureForm(Form form, string folder, string name)
    {
        form.ShowInTaskbar = false;
        form.Show();
        form.Refresh();
        Application.DoEvents();
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
        var clientOrigin = form.PointToScreen(Point.Empty);
        var bounds = new Rectangle(clientOrigin.X - form.Left, clientOrigin.Y - form.Top,
            form.ClientSize.Width, form.ClientSize.Height);
        if (!new Rectangle(Point.Empty, bitmap.Size).Contains(bounds)) bounds = new Rectangle(Point.Empty, bitmap.Size);
        using var captured = bitmap.Clone(bounds, PixelFormat.Format24bppRgb);
        captured.Save(Path.Combine(folder, name), ImageFormat.Png);
        form.Hide();
    }
}
