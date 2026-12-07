namespace ParkRegistry;

internal static class Roles
{
    public const string Admin = "Administrator";
    public const string Engineer = "Engineer";
    public const string Manager = "Manager";
}

internal sealed record Credentials(string Login, string Password);
internal sealed record SessionUser(int Id, string Login, string Name, string Role, string RoleName);
internal sealed record Account(SessionUser User, string Hash, bool Active);
internal sealed record Option(int Id, string Text, string? Code = null)
{
    public override string ToString() => Text;
}

internal sealed record Catalogs(
    List<Option> EquipmentTypes, List<Option> Models, List<Option> Locations,
    List<Option> Statuses, List<Option> ComponentTypes, List<Option> ComponentModels);

internal sealed record CatalogInput(string? Name, string? Code, string? Manufacturer, int? Parent, string? Serial);

internal sealed record EquipmentRow(
    int Id, string Number, int ModelId, int LocationId, int StatusId,
    string Model, string Type, string Location, string Status, string StatusCode,
    string? Serial, DateOnly? CommissionedOn, string Version
);

internal sealed record EquipmentPage(List<EquipmentRow> Items, int Page, int Total, int PageSize);
internal sealed record EquipmentInput(
    string Number, int ModelId, int LocationId, int StatusId,
    string? Serial, DateOnly? CommissionedOn, string? Version = null
);

internal sealed record InstallationRow(
    int ComponentId, string Slot, string Type, string Model, string? Serial,
    DateTime InstalledAt, DateTime? RemovedAt
);

internal sealed record JournalRow(string Kind, DateTime When, string Author, string Description);
internal sealed record EquipmentDetails(EquipmentRow Card, List<InstallationRow> Installations, List<JournalRow> Journal);

internal sealed record ComponentInput(
    string Version, string? Slot = null, int? PreviousId = null, int? ComponentId = null, string? Description = null
);

internal sealed record VersionResult(int Id, string Version);
internal sealed record GroupRow(string Type, string Status, int Count);
internal sealed record Summary(List<GroupRow> Groups, int Total, DateTime When, string Location);
internal sealed record ApiProblem(string Message);

internal sealed class RuleException(int code, string message) : Exception(message)
{
    public int Code { get; } = code;
}
