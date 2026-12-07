using Microsoft.Data.Sqlite;

namespace ParkRegistry;

internal static class SelfTest
{
    public static async Task Run(string directory, string? postgres = null)
    {
        var dbFile = Path.Combine(directory, "test-" + Guid.NewGuid().ToString("N") + ".sqlite3");
        var store = new RegistryStore(dbFile, postgres);
        store.Initialize(prepareDemo: postgres is null);
        using var api = RegistryApi.Start(store);
        using var admin = api.CreateClient();
        using var admin2 = api.CreateClient();
        using var engineer = api.CreateClient();
        using var manager = api.CreateClient();
        var passed = new List<string>();
        await admin.CheckDatabaseConnection();
        await Status(401, () => admin.List());
        await Status(401, () => admin.Login("admin", "incorrect"));
        Need((await admin.Login("admin", RegistryStore.DemoPassword)).Role == Roles.Admin, "admin");
        await admin2.Login("admin", RegistryStore.DemoPassword);
        await engineer.Login("engineer", RegistryStore.DemoPassword);
        await manager.Login("manager", RegistryStore.DemoPassword);
        await manager.Logout();
        await Status(401, () => manager.List());
        await manager.Login("manager", RegistryStore.DemoPassword);
        passed.Add("К1. Вход, отказ с неверным паролем, ограничение доступа до входа и после выхода.");

        var demo = await admin.List();
        var server = demo.Items.Single(a => a.Number == "SRV-0042");
        Need(server.CommissionedOn is not null, "дата ввода из учебных данных");
        var candidate = new EquipmentInput("TST-0031", server.ModelId, server.LocationId, server.StatusId, null, null);
        await Status(403, () => manager.Update(server.Id, candidate with { Version = server.Version }));
        await Status(403, () => engineer.Create(candidate));
        passed.Add("К2. Сервер отклоняет операции, недоступные роли.");

        var catalogs = await admin.Catalogs();
        var reserve = catalogs.Locations.Single(l => l.Code == "B-01");
        var commissioningDate = new DateOnly(2026, 9, 1);
        var first = await admin.Create(candidate with { LocationId = reserve.Id, CommissionedOn = commissioningDate });
        await Status(409, () => admin.Create(candidate with { Number = " tst-0031 ", LocationId = reserve.Id }));
        var found = (await admin.List("tst-0031")).Items.Single();
        Need(found.Id == first.Id && found.CommissionedOn == commissioningDate, "поиск нормализованного номера и дата ввода");
        passed.Add("К3. Поиск нормализует инвентарный номер. Вторая запись отклоняется.");

        var before = await engineer.Details(server.Id);
        var original = before.Installations.Single(a => a.Slot == "BAY-02");
        var available = (await engineer.Available()).Single(c => c.Text.Contains("SSD-096", StringComparison.Ordinal));
        var alreadyUsed = (await engineer.Details(demo.Items.Single(a => a.Number == "SRV-0047").Id))
            .Installations.Single().ComponentId;
        await Status(409, () => engineer.Change(server.Id, "component-replacements",
            new(before.Card.Version, "BAY-02", original.ComponentId, alreadyUsed)));
        var afterConflict = await engineer.Details(server.Id);
        AssertOriginal(afterConflict, before, original);
        passed.Add("К5. Занятая деталь отклоняется. Версия, состав и журнал сохраняются.");

        using (var connection = store.Open())
        using (var sql = connection.CreateCommand())
        {
            sql.CommandText = postgres is not null ? """
                ALTER TABLE EquipmentEvent ADD CONSTRAINT self_test_fail_event CHECK (Kind <> 'replaced');
                """ : """
                CREATE TRIGGER self_test_fail_event BEFORE INSERT ON EquipmentEvent
                WHEN NEW.Kind = 'replaced' BEGIN SELECT RAISE(ABORT, 'self-test'); END;
                """;
            sql.ExecuteNonQuery();
            try
            {
                await Status(500, () => engineer.Change(server.Id, "component-replacements",
                    new(before.Card.Version, "BAY-02", original.ComponentId, available.Id)));
            }
            finally
            {
                sql.CommandText = postgres is not null
                    ? "ALTER TABLE EquipmentEvent DROP CONSTRAINT self_test_fail_event"
                    : "DROP TRIGGER self_test_fail_event";
                sql.ExecuteNonQuery();
            }
        }
        AssertOriginal(await engineer.Details(server.Id), before, original);
        Need((await engineer.Available()).Any(a => a.Id == available.Id), "новая деталь осталась свободной");
        passed.Add("К8. Ошибка записи журнала откатывает замену и изменение версии.");

        var replacement = await engineer.Change(server.Id, "component-replacements",
            new(before.Card.Version, "bay-02", original.ComponentId, available.Id));
        var current = await engineer.Details(server.Id);
        var updated = current.Installations.Single(a => a.Slot == original.Slot);
        var previous = (await engineer.Details(server.Id, updated.InstalledAt.AddMilliseconds(-1))).Installations
            .Single(a => a.Slot == original.Slot);
        var atChange = (await engineer.Details(server.Id, updated.InstalledAt)).Installations.Single(a => a.Slot == original.Slot);
        Need(replacement.Version == current.Card.Version && updated.ComponentId == available.Id, "новая установка");
        Need(previous.ComponentId == original.ComponentId && previous.RemovedAt == updated.InstalledAt
            && atChange.ComponentId == available.Id, "границы интервалов");
        Need(current.Journal.Count(x => x.Kind == "replaced") == 1 && current.Journal[0].Author == "Демо-инженер", "событие замены");
        passed.Add("К4. Замена регистрирует обе установки и одно событие. История на дату верна.");

        var location = catalogs.Locations.Single(c => c.Code == "A-01");
        var report = await manager.Report(location.Id);
        Need(report.Total == 2 && report.Groups.Count == 2 && report.Location.Contains("A-01", StringComparison.Ordinal), "сводка A-01");
        passed.Add("К6. Сводка по A-01 содержит две карточки и две группы.");

        var prior = await admin.Details(first.Id);
        var state = candidate with { LocationId = reserve.Id, Version = prior.Card.Version };
        var results = await Task.WhenAll(TryUpdate(admin, first.Id, state with { Serial = "VERSION-A" }),
            TryUpdate(admin2, first.Id, state with { Serial = "VERSION-B" }));
        Need(results.Order().SequenceEqual([200, 409]), "параллельное редактирование");
        var after = await admin.Details(first.Id);
        Need(after.Journal.Count == prior.Journal.Count + 1 && after.Card.Serial is "VERSION-A" or "VERSION-B", "единственное подтверждённое изменение");
        passed.Add("К7. Два сохранения одной версии дают одно подтверждение и один конфликт.");

        var install = await engineer.Change(server.Id, "components",
            new(current.Card.Version, "BAY-03", ComponentId: original.ComponentId));
        var remove = await engineer.Change(server.Id, "component-removals",
            new(install.Version, "BAY-03", original.ComponentId));
        await engineer.Change(server.Id, "maintenance", new(remove.Version, Description: "Проверка крепления корпуса"));
        var afterService = await engineer.Details(server.Id);
        Need(afterService.Installations.All(c => c.Slot != "BAY-03")
            && afterService.Journal.Take(3).Select(x => x.Kind).SequenceEqual(["maintenance", "removed", "installed"]), "установка, снятие и работы");
        var newLocation = await admin.AddCatalog("location", new("Контрольное помещение", "Z-01", null, null, null));
        Need((await admin.Catalogs()).Locations.Any(x => x.Id == newLocation && x.Code == "Z-01"), "справочник");
        passed.Add("Дополнительно. Проверены установка, снятие, регистрация работ и пополнение справочника.");

        if (postgres is null)
        {
            var backupPath = Path.Combine(directory, "test-backup-" + Guid.NewGuid().ToString("N") + ".sqlite3");
            using var source = (SqliteConnection)store.Open();
            using var backup = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = backupPath }.ToString());
            backup.Open();
            source.BackupDatabase(backup);
            using var command = backup.CreateCommand();
            command.CommandText = "PRAGMA integrity_check";
            Need((string?)command.ExecuteScalar() == "ok", "целостность резервной копии");
            command.CommandText = "SELECT COUNT(*) FROM Equipment";
            Need(Convert.ToInt32(command.ExecuteScalar()) == (await admin.List()).Total, "записи после резервного копирования");
            passed.Add("К9. Резервная копия SQLite читается, проверка целостности и контрольное количество совпали.");
        }
        await File.WriteAllLinesAsync(Path.Combine(directory, "result.txt"), passed);
    }

    private static void AssertOriginal(EquipmentDetails after, EquipmentDetails before, InstallationRow old)
    {
        Need(after.Card.Version == before.Card.Version && after.Journal.Count == before.Journal.Count
            && after.Installations.Single(a => a.Slot == old.Slot).ComponentId == old.ComponentId, "сохранение исходного состояния");
    }

    private static async Task<int> TryUpdate(RegistryClient client, int id, EquipmentInput proposed)
    {
        try { await client.Update(id, proposed); return 200; }
        catch (RuleException ex) { return ex.Code; }
    }

    private static async Task Status(int expected, Func<Task> action)
    {
        try { await action(); }
        catch (RuleException ex) when (ex.Code == expected) { return; }
        throw new InvalidOperationException($"Ожидался HTTP {expected}.");
    }

    private static void Need(bool condition, string check)
    {
        if (!condition)
            throw new InvalidOperationException($"Проверка не прошла: {check}.");
    }
}
