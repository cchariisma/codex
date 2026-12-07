using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Npgsql;

namespace ParkRegistry;

internal sealed partial class RegistryStore(string sqliteFile, string? postgres)
{
    private const int PageSize = 25;
    private readonly Lazy<string>? postgresConnection = postgres is null ? null : new(() => postgres);

    public RegistryStore() : this("", null)
    {
        postgresConnection = new(PostgresSettings.ReadConnection);
    }

    private const string CardQuery = """
        SELECT e.Id, e.InventoryNumber, e.ModelId, e.LocationId, e.StatusId,
               m.Manufacturer, m.Name, k.Name, l.Code, s.Name, s.Code,
               e.SerialNumber, e.CommissionedOn, e.Version
        FROM Equipment e
        JOIN EquipmentModel m ON m.Id = e.ModelId
        JOIN EquipmentType k ON k.Id = m.TypeId
        JOIN Location l ON l.Id = e.LocationId
        JOIN AssetStatus s ON s.Id = e.StatusId
        """;

    private const string EquipmentFilter = """
        WHERE (@number IS NULL OR e.InventoryNumber LIKE @number)
          AND (@type IS NULL OR m.TypeId = @type)
          AND (@place IS NULL OR e.LocationId = @place)
          AND (@status IS NULL OR e.StatusId = @status)
        """;

    private const string ComponentLabel = """
        SELECT c.Id, t.Name, m.Manufacturer, m.Name, c.SerialNumber
        FROM Component c
        JOIN ComponentModel m ON m.Id = c.ModelId
        JOIN ComponentType t ON t.Id = m.TypeId
        """;

    public DbConnection Open()
    {
        DbConnection connection;
        if (postgresConnection is null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(sqliteFile))!);
            connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = sqliteFile, ForeignKeys = true, DefaultTimeout = 8
            }.ToString());
        }
        else
        {
            connection = new NpgsqlConnection(postgresConnection.Value);
        }
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    public void CheckConnection()
    {
        using var connection = Open();
        if (ToInt(Scalar(connection, null, "SELECT COUNT(*) FROM UserAccount")) == 0)
            throw new RuleException(503, "В схеме нет учётных записей. Импортируйте park_registry.sql.");
    }

    public void Initialize(bool prepareDemo)
    {
        if (postgresConnection is not null && !prepareDemo)
        {
            CheckConnection();
            return;
        }
        using var connection = Open();
        if (postgresConnection is null)
            Scalar(connection, null, "PRAGMA journal_mode=WAL");

        var source = postgresConnection is null ? "sqlite" : "postgresql";
        using var resource = typeof(RegistryStore).Assembly
            .GetManifestResourceStream($"ParkRegistry.database.{source}.sql")!;
        using var reader = new StreamReader(resource);
        using var tx = WriteTransaction(connection);
        Execute(connection, tx, reader.ReadToEnd());
        if (prepareDemo && ToInt(Scalar(connection, tx, "SELECT COUNT(*) FROM UserAccount")) == 0)
            Seed(connection, tx);
        tx.Commit();
    }

    public Account? GetAccount(string query, bool selectById = false)
    {
        using var connection = Open();
        var filter = selectById ? "u.Id" : "u.Login";
        object normalized = selectById ? int.Parse(query, CultureInfo.InvariantCulture) : query;
        var sql = $"""
            SELECT u.Id, u.Login, u.DisplayName, r.Code, r.Name, u.PasswordHash, u.IsActive
            FROM UserAccount u JOIN Role r ON r.Id = u.RoleId WHERE {filter} = @value
            """;
        return Read(connection, null, sql, r => new Account(
            new SessionUser(r.GetInt32(0), r.GetString(1).ToLowerInvariant(), r.GetString(2),
                r.GetString(3), r.GetString(4)), r.GetString(5), r.GetBoolean(6)),
            ("@value", normalized)).SingleOrDefault();
    }

    public Catalogs ReadCatalogs()
    {
        using var connection = Open();
        using var tx = ReadTransaction(connection);
        List<Option> Names(string table) => Read(connection, tx,
            $"SELECT Id, Name FROM {table} ORDER BY Name, Id",
            r => new Option(r.GetInt32(0), r.GetString(1)));
        List<Option> Models(string table) => Read(connection, tx,
            $"SELECT Id, Manufacturer, Name FROM {table} ORDER BY Manufacturer, Name, Id",
            r => new Option(r.GetInt32(0), $"{r.GetString(1)} {r.GetString(2)}"));

        return new Catalogs(Names("EquipmentType"), Models("EquipmentModel"),
            Read(connection, tx, "SELECT Id, Code, Name FROM Location ORDER BY Code",
                r => new Option(r.GetInt32(0), $"{r.GetString(1)} · {r.GetString(2)}", r.GetString(1))),
            Read(connection, tx, "SELECT Id, Code, Name FROM AssetStatus ORDER BY Id",
                r => new Option(r.GetInt32(0), r.GetString(2), r.GetString(1))),
            Names("ComponentType"), Models("ComponentModel"));
    }

    public int AddCatalog(string kind, CatalogInput input)
    {
        using var connection = Open();
        using var tx = WriteTransaction(connection);
        var id = kind switch
        {
            "equipment-type" => AddName(connection, tx, "EquipmentType", input),
            "equipment-model" => AddModel(connection, tx, "EquipmentModel", "EquipmentType", input),
            "component-type" => AddName(connection, tx, "ComponentType", input),
            "component-model" => AddModel(connection, tx, "ComponentModel", "ComponentType", input),
            "location" => AddNamedCode(connection, tx, "Location", input),
            "status" => AddNamedCode(connection, tx, "AssetStatus", input),
            "component" => AddComponent(connection, tx, input),
            _ => throw new RuleException(404, "Справочник не найден.")
        };
        tx.Commit();
        return id;
    }

    public EquipmentPage List(string? number, int? type, int? place, int? status, int page)
    {
        var prefix = string.IsNullOrWhiteSpace(number) ? null : Key(number, 32, "Инвентарный номер");
        using var connection = Open();
        using var tx = ReadTransaction(connection);
        var args = new (string, object?)[]
        {
            ("@number", prefix is null ? null : prefix + "%"), ("@type", type),
            ("@place", place), ("@status", status)
        };
        const string countQuery = """
            SELECT COUNT(*) FROM Equipment e JOIN EquipmentModel m ON m.Id = e.ModelId
            """;
        var count = ToInt(Scalar(connection, tx, countQuery + "\n" + EquipmentFilter, args));
        var actualPage = Math.Clamp(page, 1, Math.Max(1, (count + PageSize - 1) / PageSize));
        var items = Read(connection, tx, $"{CardQuery}\n{EquipmentFilter}\nORDER BY e.InventoryNumber LIMIT @take OFFSET @skip",
            ReadCard, [.. args, ("@skip", (actualPage - 1) * PageSize), ("@take", PageSize)]);
        return new(items, actualPage, count, PageSize);
    }

    public EquipmentDetails Details(int id, DateTime? asOf)
    {
        using var connection = Open();
        using var tx = ReadTransaction(connection);
        var card = FindCard(connection, tx, id);
        var filter = asOf.HasValue
            ? "i.InstalledAt <= @asOf AND (i.RemovedAt IS NULL OR @asOf < i.RemovedAt)"
            : "i.RemovedAt IS NULL";
        (string, object?)[] parameters = asOf.HasValue
            ? [("@id", id), ("@asOf", asOf.Value.ToUniversalTime())]
            : [("@id", id)];
        var installations = Read(connection, tx, $"""
            SELECT c.Id, i.SlotCode, t.Name, m.Manufacturer, m.Name, c.SerialNumber, i.InstalledAt, i.RemovedAt
            FROM ComponentInstallation i
            JOIN Component c ON c.Id = i.ComponentId
            JOIN ComponentModel m ON m.Id = c.ModelId
            JOIN ComponentType t ON t.Id = m.TypeId
            WHERE i.EquipmentId = @id AND {filter}
            ORDER BY i.SlotCode
            """, r => new InstallationRow(r.GetInt32(0), r.GetString(1), r.GetString(2),
                $"{r.GetString(3)} {r.GetString(4)}", NullableString(r, 5), ReadUtc(r, 6),
                r.IsDBNull(7) ? null : ReadUtc(r, 7)), parameters);
        var journal = Read(connection, tx, """
            SELECT a.Kind, a.RegisteredAt, u.DisplayName, a.Description
            FROM EquipmentEvent a JOIN UserAccount u ON u.Id = a.AuthorId
            WHERE a.EquipmentId = @id ORDER BY a.RegisteredAt DESC, a.Id DESC
            """, r => new JournalRow(r.GetString(0), ReadUtc(r, 1), r.GetString(2), r.GetString(3)), ("@id", id));
        return new(card, installations, journal);
    }

    public List<Option> AvailableComponents()
    {
        using var connection = Open();
        return Read(connection, null, ComponentLabel + """

            WHERE NOT EXISTS (SELECT 1 FROM ComponentInstallation i WHERE i.ComponentId = c.Id AND i.RemovedAt IS NULL)
            ORDER BY t.Name, m.Manufacturer, m.Name, c.Id
            """, r => new Option(r.GetInt32(0), $"{r.GetString(1)} · {r.GetString(2)} {r.GetString(3)}"
                + $" · {NullableString(r, 4) ?? "экз."} [{r.GetInt32(0)}]"));
    }

    public Summary GetSummary(int? place)
    {
        using var connection = Open();
        using var tx = ReadTransaction(connection);
        var location = place is null ? "Все места" : Read(connection, tx,
            "SELECT Code, Name FROM Location WHERE Id = @id",
            r => $"{r.GetString(0)} · {r.GetString(1)}", ("@id", place)).SingleOrDefault()
            ?? throw new RuleException(404, "Место не найдено.");
        var groups = Read(connection, tx, """
            SELECT t.Name, s.Name, COUNT(*)
            FROM Equipment e JOIN EquipmentModel m ON m.Id = e.ModelId
            JOIN EquipmentType t ON t.Id = m.TypeId JOIN AssetStatus s ON s.Id = e.StatusId
            WHERE @place IS NULL OR e.LocationId = @place
            GROUP BY t.Name, s.Name ORDER BY t.Name, s.Name
            """, r => new GroupRow(r.GetString(0), r.GetString(1), ToInt(r.GetValue(2))), ("@place", place));
        return new(groups, groups.Sum(g => g.Count), Now(), location);
    }

    public VersionResult SaveEquipment(int author, int? id, EquipmentInput proposed)
    {
        var number = Key(proposed.Number, 32, "Инвентарный номер");
        var serial = Text(proposed.Serial, 80, "Серийный номер", false);
        var date = proposed.CommissionedOn;

        using var connection = Open();
        using var tx = WriteTransaction(connection);
        var now = Now();
        var model = Read(connection, tx, "SELECT Manufacturer, Name FROM EquipmentModel WHERE Id = @id",
            r => $"{r.GetString(0)} {r.GetString(1)}", ("@id", proposed.ModelId)).SingleOrDefault()
            ?? throw new RuleException(400, "Выберите модель оборудования.");
        var place = Lookup(connection, tx, "Location", "Code", proposed.LocationId, "Выберите место размещения.");
        var status = Read(connection, tx, "SELECT Code, Name FROM AssetStatus WHERE Id = @id",
            r => (r.GetString(0), r.GetString(1)), ("@id", proposed.StatusId)).SingleOrDefault();
        if (status.Item1 is null)
            throw new RuleException(400, "Выберите состояние оборудования.");
        var args = new (string, object?)[]
        {
            ("@number", number), ("@model", proposed.ModelId), ("@place", proposed.LocationId),
            ("@status", proposed.StatusId), ("@serial", serial), ("@commissioned", date), ("@now", now)
        };

        if (id is null)
        {
            id = Insert(connection, tx, "Equipment",
                "InventoryNumber, ModelId, LocationId, StatusId, SerialNumber, CommissionedOn, UpdatedAt",
                "@number, @model, @place, @status, @serial, @commissioned, @now", args);
            AddEvent(connection, tx, id.Value, author, "created", now,
                $"Поставлено на учёт {number} · {model} · {place} · {status.Item2}.");
        }
        else
        {
            var old = FindCard(connection, tx, id.Value);
            const string update = """
                UPDATE Equipment SET InventoryNumber = @number, ModelId = @model,
                LocationId = @place, StatusId = @status, SerialNumber = @serial,
                CommissionedOn = @commissioned, UpdatedAt = @now, Version = Version + 1
                """;
            var changed = Execute(connection, tx,
                update + " WHERE Id = @id AND Version = @version",
                [.. args, ("@id", id.Value), ("@version", VersionValue(proposed.Version))]);
            EnsureUpdated(changed);
            if (status.Item1 == "RETIRED" && ToInt(Scalar(connection, tx, """
                    SELECT COUNT(*) FROM ComponentInstallation WHERE EquipmentId = @id AND RemovedAt IS NULL
                    """, ("@id", id.Value))) > 0)
                throw new RuleException(409, "Сначала снимите активные комплектующие с этого устройства.");
            var changes = new List<string>();
            DescribeChange(changes, "номер", old.Number, number);
            DescribeChange(changes, "модель", old.Model, model);
            DescribeChange(changes, "место", old.Location, place);
            DescribeChange(changes, "статус", old.Status, status.Item2);
            DescribeChange(changes, "серийный номер", old.Serial, serial);
            DescribeChange(changes, "дата ввода", old.CommissionedOn?.ToString("dd.MM.yyyy"), proposed.CommissionedOn?.ToString("dd.MM.yyyy"));
            AddEvent(connection, tx, id.Value, author, "updated", now,
                changes.Count > 0 ? $"Изменено: {string.Join(" · ", changes)}." : "Карточка сохранена без изменения реквизитов.");
        }

        var version = ReadVersion(connection, tx, id.Value);
        tx.Commit();
        return new(id.Value, version);
    }

    public VersionResult Replace(int id, int author, ComponentInput input)
    {
        var slot = Key(input.Slot, 15, "Позиция установки");
        var previousId = RequireId(input.PreviousId, "Выберите установленную комплектующую.");
        var nextId = RequireId(input.ComponentId, "Выберите доступную комплектующую.");
        if (previousId == nextId)
            throw new RuleException(400, "Для замены требуется другой экземпляр комплектующей.");

        using var connection = Open();
        using var tx = WriteTransaction(connection);
        var now = Now();
        ClaimEditableCard(connection, tx, id, input.Version, now);
        var previous = ComponentInfo(connection, tx, previousId);
        var next = ComponentInfo(connection, tx, nextId);
        if (previous.Type != next.Type)
            throw new RuleException(400, "Для замены требуется комплектующая того же типа.");

        CloseInstallation(connection, tx, id, slot, previousId, now);
        InsertInstallation(connection, tx, id, slot, nextId, now);
        AddEvent(connection, tx, id, author, "replaced", now, $"{slot}: {previous.Label} → {next.Label}.");
        var version = ReadVersion(connection, tx, id);
        tx.Commit();
        return new(id, version);
    }

    public VersionResult ChangeComponents(int id, int author, ComponentInput input, string operation)
    {
        string? slot = null;
        var component = 0;
        var note = "";
        if (operation == "maintenance")
            note = Text(input.Description, 500, "Описание работы")!;
        else
        {
            slot = Key(input.Slot, 15, "Позиция установки");
            component = RequireId(operation == "installed" ? input.ComponentId : input.PreviousId, "Выберите комплектующую.");
        }
        using var connection = Open();
        using var tx = WriteTransaction(connection);
        var now = Now();
        ClaimEditableCard(connection, tx, id, input.Version, now);
        if (slot is not null)
        {
            var selected = ComponentInfo(connection, tx, component);
            if (operation == "installed")
                InsertInstallation(connection, tx, id, slot, component, now);
            else
                CloseInstallation(connection, tx, id, slot, component, now);
            note = $"{slot}: {selected.Label}.";
        }
        AddEvent(connection, tx, id, author, operation, now, note);
        var version = ReadVersion(connection, tx, id);
        tx.Commit();
        return new(id, version);
    }

    private void ClaimEditableCard(DbConnection connection, DbTransaction tx, int id, string version, DateTime now)
    {
        var changed = Execute(connection, tx, """
            UPDATE Equipment SET UpdatedAt = @now, Version = Version + 1
            WHERE Id = @id AND Version = @version
             AND StatusId IN (SELECT Id FROM AssetStatus WHERE Code <> 'RETIRED')
            """, ("@id", id), ("@version", VersionValue(version)), ("@now", now));
        if (changed > 0)
            return;
        if (FindCard(connection, tx, id).StatusCode == "RETIRED")
            throw new RuleException(409, "Устройство выведено из эксплуатации.");
        EnsureUpdated(changed);
    }

    private static void CloseInstallation(DbConnection connection, DbTransaction tx, int id, string slot, int previousId, DateTime now)
    {
        var updated = Execute(connection, tx, """
            UPDATE ComponentInstallation SET RemovedAt = @now
            WHERE EquipmentId = @id AND SlotCode = @slot AND ComponentId = @previous AND RemovedAt IS NULL
            """, ("@id", id), ("@slot", slot), ("@previous", previousId), ("@now", now));
        if (updated != 1)
            throw new RuleException(409, "Состав по этой позиции изменился. Обновите карточку.");
    }

    private static void InsertInstallation(DbConnection connection, DbTransaction tx, int id, string slot, int componentId, DateTime now)
    {
        Execute(connection, tx, """
            INSERT INTO ComponentInstallation (EquipmentId, ComponentId, SlotCode, InstalledAt)
            VALUES (@id, @component, @slot, @now)
            """, ("@id", id), ("@component", componentId), ("@slot", slot), ("@now", now));
    }

    private static void AddEvent(DbConnection connection, DbTransaction tx, int id, int author,
        string kind, DateTime now, string description)
    {
        Execute(connection, tx, """
            INSERT INTO EquipmentEvent (EquipmentId, AuthorId, Kind, RegisteredAt, Description)
            VALUES (@id, @author, @kind, @now, @description)
            """, ("@id", id), ("@author", author), ("@kind", kind), ("@now", now), ("@description", description));
    }

    private static (string Type, string Label) ComponentInfo(DbConnection connection, DbTransaction tx, int id)
    {
        var component = Read(connection, tx, ComponentLabel + "\nWHERE c.Id = @id",
            r => (r.GetString(1), $"{r.GetString(2)} {r.GetString(3)} [{NullableString(r, 4) ?? id.ToString()}]"),
            ("@id", id)).SingleOrDefault();
        if (component.Item1 is null)
            throw new RuleException(400, "Комплектующая не найдена.");
        return component;
    }

    private static EquipmentRow FindCard(DbConnection connection, DbTransaction tx, int id) =>
        Read(connection, tx, CardQuery + "\nWHERE e.Id = @id", ReadCard, ("@id", id)).SingleOrDefault()
        ?? throw new RuleException(404, "Карточка оборудования не найдена.");

    private static EquipmentRow ReadCard(DbDataReader r) => new(r.GetInt32(0), r.GetString(1), r.GetInt32(2),
        r.GetInt32(3), r.GetInt32(4), $"{r.GetString(5)} {r.GetString(6)}", r.GetString(7),
        r.GetString(8), r.GetString(9), r.GetString(10), NullableString(r, 11),
        r.IsDBNull(12) ? null : DateOnly.FromDateTime(r.GetDateTime(12)), VersionString(r.GetValue(13)));

    private int AddName(DbConnection connection, DbTransaction tx, string table, CatalogInput input) =>
        Insert(connection, tx, table, "Name", "@name", ("@name", Text(input.Name, 100, "Название")));

    private int AddModel(DbConnection connection, DbTransaction tx, string table, string parentTable, CatalogInput input)
    {
        var parent = RequireId(input.Parent, "Выберите тип.");
        Lookup(connection, tx, parentTable, "Name", parent, "Тип не найден.");
        return Insert(connection, tx, table, "TypeId, Manufacturer, Name", "@parent, @brand, @name",
            ("@parent", parent), ("@brand", Text(input.Manufacturer, 80, "Производитель")),
            ("@name", Text(input.Name, 100, "Модель")));
    }

    private int AddNamedCode(DbConnection connection, DbTransaction tx, string table, CatalogInput input) =>
        Insert(connection, tx, table, "Code, Name", "@code, @name",
            ("@code", Key(input.Code, 32, "Код")), ("@name", Text(input.Name, 100, "Название")));

    private int AddComponent(DbConnection connection, DbTransaction tx, CatalogInput input)
    {
        var parent = RequireId(input.Parent, "Выберите модель комплектующей.");
        Lookup(connection, tx, "ComponentModel", "Name", parent, "Модель комплектующей не найдена.");
        return Insert(connection, tx, "Component", "ModelId, SerialNumber", "@parent, @serial",
            ("@parent", parent), ("@serial", Text(input.Serial, 80, "Серийный номер", false)));
    }

    private static string Lookup(DbConnection connection, DbTransaction tx, string table, string field, int id, string error) =>
        Scalar(connection, tx, $"SELECT {field} FROM {table} WHERE Id = @id", ("@id", id)) as string
        ?? throw new RuleException(400, error);

    private static void EnsureUpdated(int changed)
    {
        if (changed != 1)
            throw new RuleException(409, "Карточка уже изменилась. Обновите её и повторите действие.");
    }

    private static void DescribeChange(List<string> changes, string field, string? old, string? value)
    {
        if (old != value)
            changes.Add($"{field}: {old ?? "—"} → {value ?? "—"}");
    }

    private static int RequireId(int? id, string error) =>
        id is > 0 ? id.Value : throw new RuleException(400, error);

    public static string Key(string? value, int max, string field)
    {
        var upper = (value ?? "").Trim().ToUpperInvariant();
        if (upper.Length == 0 || upper.Length > max || !KeyPattern().IsMatch(upper))
            throw new RuleException(400, $"{field}: используйте латинские буквы, цифры и дефис. Первый символ — буква или цифра.");
        return upper;
    }

    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();

    private static string? Text(string? text, int max, string field, bool required = true)
    {
        var value = text?.Trim();
        if (value?.Length > max)
            throw new RuleException(400, $"{field}: допустимо до {max} символов.");
        if (!string.IsNullOrEmpty(value))
            return value;
        return required ? throw new RuleException(400, $"Заполните поле «{field}».") : null;
    }

    private static long VersionValue(string? version)
    {
        if (long.TryParse(version, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0)
            return value;
        throw new RuleException(400, "Версия карточки недействительна. Загрузите карточку заново.");
    }

    private static string VersionString(object value) =>
        Convert.ToString(value, CultureInfo.InvariantCulture)!;

    private static string ReadVersion(DbConnection connection, DbTransaction tx, int id) =>
        VersionString(Scalar(connection, tx, "SELECT Version FROM Equipment WHERE Id = @id", ("@id", id))!);

    private static string? NullableString(DbDataReader r, int index) => r.IsDBNull(index) ? null : r.GetString(index);
    private static int ToInt(object? count) => Convert.ToInt32(count, CultureInfo.InvariantCulture);
    private static DateTime ReadUtc(DbDataReader r, int index) => DateTime.SpecifyKind(r.GetDateTime(index), DateTimeKind.Utc);

    private static DateTime Now()
    {
        var time = DateTime.UtcNow;
        return new(time.Ticks - time.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc);
    }

    private static int Insert(DbConnection connection, DbTransaction tx, string table, string columns,
        string values, params (string, object?)[] args)
    {
        var sql = $"INSERT INTO {table} ({columns}) VALUES ({values}) RETURNING Id";
        return ToInt(Scalar(connection, tx, sql, args));
    }

    private static DbTransaction WriteTransaction(DbConnection connection) =>
        connection is SqliteConnection sqlite ? sqlite.BeginTransaction(deferred: false) :
        connection.BeginTransaction(IsolationLevel.ReadCommitted);

    private static DbTransaction ReadTransaction(DbConnection connection) =>
        connection is SqliteConnection sqlite ? sqlite.BeginTransaction(deferred: true) :
        connection.BeginTransaction(IsolationLevel.RepeatableRead);

    private static List<T> Read<T>(DbConnection connection, DbTransaction? tx, string sql,
        Func<DbDataReader, T> convert, params (string, object?)[] parameters)
    {
        using var cmd = Command(connection, tx, sql, parameters);
        using var reader = cmd.ExecuteReader();
        var results = new List<T>();
        while (reader.Read())
            results.Add(convert(reader));
        return results;
    }

    private static object? Scalar(DbConnection connection, DbTransaction? tx, string sql, params (string, object?)[] parameters)
    {
        using var cmd = Command(connection, tx, sql, parameters);
        return cmd.ExecuteScalar();
    }

    private static int Execute(DbConnection connection, DbTransaction? tx, string sql, params (string, object?)[] parameters)
    {
        using var cmd = Command(connection, tx, sql, parameters);
        return cmd.ExecuteNonQuery();
    }

    private static DbCommand Command(DbConnection connection, DbTransaction? tx, string sql, (string, object?)[] values)
    {
        var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (key, value) in values)
        {
            var parameter = cmd.CreateParameter();
            parameter.ParameterName = key;
            parameter.Value = value ?? DBNull.Value;
            if (value is DateOnly || key == "@commissioned")
                parameter.DbType = DbType.Date;
            if (value is null && key is "@type" or "@place" or "@status")
                parameter.DbType = DbType.Int32;
            else if (value is null && key is "@number" or "@serial")
                parameter.DbType = DbType.String;
            cmd.Parameters.Add(parameter);
        }
        return cmd;
    }
}
