using System.Text.Json;

namespace Prototype;

public sealed class AccountStateStore
{
    private readonly string _filePath;

    public AccountStateStore(string filePath) => _filePath = filePath;

    public void Save(IEnumerable<Account> accounts)
    {
        var snapshot = accounts.Select(a => new AccountDto(a.Id, a.Balance)).ToList();
        var json = JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true });

        // Skriv og flush direkte til filen
        using var fs = new FileStream(_filePath, FileMode.Create, FileAccess.Write, FileShare.None);
        var bytes = System.Text.Encoding.UTF8.GetBytes(json);
        fs.Write(bytes, 0, bytes.Length);
        fs.Flush(flushToDisk: true);
    }

    public Dictionary<string, Account> LoadOrCreate(params (string Id, decimal Balance)[] defaults)
    {
        if (!File.Exists(_filePath))
        {
            var created = defaults.ToDictionary(x => x.Id, x => new Account(x.Id, x.Balance));
            Save(created.Values);
            return created;
        }

        var json = File.ReadAllText(_filePath);
        var list = JsonSerializer.Deserialize<List<AccountDto>>(json) ?? [];
        return list.ToDictionary(x => x.Id, x => new Account(x.Id, x.Balance));
    }

    private sealed record AccountDto(string Id, decimal Balance);
}