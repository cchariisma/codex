using System.Net.Http.Json;

namespace ParkRegistry;

internal sealed class RegistryClient(HttpClient http) : IDisposable
{
    public async Task CheckDatabaseConnection()
    {
        using var response = await http.GetAsync("/database/connection");
        await Ensure(response);
    }

    public Task<SessionUser> Login(string login, string password) =>
        Post<SessionUser>("/session", new Credentials(login, password));
    public async Task Logout()
    {
        using var response = await http.DeleteAsync("/session");
        await Ensure(response);
    }
    public Task<Catalogs> Catalogs() => Get<Catalogs>("/catalogs");
    public Task<int> AddCatalog(string kind, CatalogInput input) => Post<int>($"/catalogs/{kind}", input);
    public Task<EquipmentPage> List(string number = "", int? type = null, int? place = null, int? status = null, int page = 1) =>
        Get<EquipmentPage>($"/equipment?number={Uri.EscapeDataString(number)}&page={page}"
            + (type.HasValue ? $"&type={type}" : "") + (place.HasValue ? $"&place={place}" : "")
            + (status.HasValue ? $"&status={status}" : ""));
    public Task<EquipmentDetails> Details(int id, DateTime? at = null) =>
        Get<EquipmentDetails>($"/equipment/{id}" + (at.HasValue ? $"?at={Uri.EscapeDataString(at.Value.ToUniversalTime().ToString("O"))}" : ""));
    public Task<VersionResult> Create(EquipmentInput input) => Post<VersionResult>("/equipment", input);
    public async Task<VersionResult> Update(int id, EquipmentInput input)
    {
        using var response = await http.PutAsJsonAsync($"/equipment/{id}", input);
        return await Read<VersionResult>(response);
    }
    public Task<List<Option>> Available() => Get<List<Option>>("/components/available");
    public Task<VersionResult> Change(int id, string operation, ComponentInput input) =>
        Post<VersionResult>($"/equipment/{id}/{operation}", input);
    public Task<Summary> Report(int? place = null) =>
        Get<Summary>("/reports/equipment-summary" + (place.HasValue ? $"?place={place}" : ""));

    private async Task<T> Get<T>(string route)
    {
        using var response = await http.GetAsync(route);
        return await Read<T>(response);
    }

    private async Task<T> Post<T>(string route, object value)
    {
        using var response = await http.PostAsJsonAsync(route, value);
        return await Read<T>(response);
    }

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        await Ensure(response);
        return await response.Content.ReadFromJsonAsync<T>() ?? throw new InvalidDataException("Сервер вернул пустой ответ.");
    }

    private static async Task Ensure(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
            return;
        ApiProblem? problem = null;
        if (response.Content.Headers.ContentType?.MediaType?.Contains("json", StringComparison.Ordinal) == true)
            problem = await response.Content.ReadFromJsonAsync<ApiProblem>();
        throw new RuleException((int)response.StatusCode, problem?.Message ?? $"Запрос завершился с кодом {(int)response.StatusCode}.");
    }

    public void Dispose() => http.Dispose();
}
