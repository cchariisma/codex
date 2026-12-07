using System.Data.Common;
using Microsoft.AspNetCore.Identity;

namespace ParkRegistry;

internal sealed partial class RegistryStore
{
    public const string DemoPassword = "DemoPark!42";

    private void Seed(DbConnection connection, DbTransaction tx)
    {
        int Name(string table, string name) =>
            Insert(connection, tx, table, "Name", "@name", ("@name", name));
        int NamedCode(string table, string code, string name) =>
            Insert(connection, tx, table, "Code, Name", "@code, @name", ("@code", code), ("@name", name));
        int Model(string table, int type, string brand, string name) =>
            Insert(connection, tx, table, "TypeId, Manufacturer, Name", "@type, @brand, @name",
                ("@type", type), ("@brand", brand), ("@name", name));

        var admin = NamedCode("Role", Roles.Admin, "Администратор");
        var engineer = NamedCode("Role", Roles.Engineer, "Инженер");
        var manager = NamedCode("Role", Roles.Manager, "Руководитель");
        var hasher = new PasswordHasher<string>();

        int Account(string login, string title, int role) =>
            Insert(connection, tx, "UserAccount", "Login, DisplayName, PasswordHash, RoleId", "@login, @name, @hash, @role",
                ("@login", login), ("@name", title), ("@hash", hasher.HashPassword(login, DemoPassword)), ("@role", role));
        var adminId = Account("ADMIN", "Демо-администратор", admin);
        Account("ENGINEER", "Демо-инженер", engineer);
        Account("MANAGER", "Демо-руководитель", manager);

        var servers = Name("EquipmentType", "Сервер");
        var desktops = Name("EquipmentType", "Рабочая станция");
        var network = Name("EquipmentType", "Сетевое устройство");
        var serverA = Model("EquipmentModel", servers, "DemoRack", "R240");
        var serverB = Model("EquipmentModel", servers, "DemoRack", "R480");
        var pc = Model("EquipmentModel", desktops, "DemoDesk", "S12");
        var sw = Model("EquipmentModel", network, "DemoSwitch", "S24");
        var roomA = NamedCode("Location", "A-01", "Серверная");
        var roomB = NamedCode("Location", "A-02", "Узел связи");
        var roomC = NamedCode("Location", "B-01", "Резервная зона");
        var working = NamedCode("AssetStatus", "ACTIVE", "В эксплуатации");
        var reserve = NamedCode("AssetStatus", "STOCK", "В резерве");
        var repair = NamedCode("AssetStatus", "REPAIR", "В ремонте");
        NamedCode("AssetStatus", "RETIRED", "Выведено");

        var installedDate = new DateTime(2026, 9, 1, 9, 0, 0, DateTimeKind.Utc);
        int Asset(string number, int model, int location, int status, string serial)
        {
            var id = Insert(connection, tx, "Equipment",
                "InventoryNumber, ModelId, LocationId, StatusId, SerialNumber, CommissionedOn, UpdatedAt",
                "@num, @model, @site, @status, @serial, @day, @when", ("@num", number), ("@model", model),
                ("@site", location), ("@status", status), ("@serial", serial), ("@day", DateOnly.FromDateTime(installedDate)),
                ("@when", installedDate));
            AddEvent(connection, tx, id, adminId, "created", installedDate, $"В демонстрационный реестр добавлено {number}.");
            return id;
        }

        var firstServer = Asset("SRV-0042", serverA, roomA, working, "R240-042");
        var secondServer = Asset("SRV-0047", serverB, roomC, reserve, "R480-047");
        Asset("WS-0108", pc, roomA, working, "S12-108");
        Asset("NET-0021", sw, roomB, working, "S24-021");
        Asset("NET-0028", sw, roomC, reserve, "S24-028");
        Asset("SRV-0051", serverA, roomC, repair, "R240-051");
        Asset("WS-0116", pc, roomB, repair, "S12-116");

        var disk = Name("ComponentType", "Накопитель");
        var ram = Name("ComponentType", "Оперативная память");
        var diskModel = Model("ComponentModel", disk, "DemoDrive", "SSD 960 ГБ");
        var ramModel = Model("ComponentModel", ram, "DemoMemory", "DDR4 32 ГБ");
        int Component(int model, string serial) =>
            Insert(connection, tx, "Component", "ModelId, SerialNumber", "@model, @serial",
                ("@model", model), ("@serial", serial));
        var oldDrive = Component(diskModel, "SSD-042");
        var occupied = Component(diskModel, "SSD-047");
        Component(diskModel, "SSD-096");
        var installedRam = Component(ramModel, "RAM-042");
        Component(ramModel, "RAM-096");
        InsertInstallation(connection, tx, firstServer, "BAY-02", oldDrive, installedDate);
        InsertInstallation(connection, tx, firstServer, "DIMM-01", installedRam, installedDate);
        InsertInstallation(connection, tx, secondServer, "BAY-02", occupied, installedDate);
        AddEvent(connection, tx, firstServer, adminId, "installed", installedDate, "Начальный состав: BAY-02 и DIMM-01.");
        AddEvent(connection, tx, secondServer, adminId, "installed", installedDate, "Начальный состав: BAY-02.");
    }
}
