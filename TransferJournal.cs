using System.Globalization;
using System.Text;

namespace Prototype;

public sealed class TransferJournal
{
    private readonly string _logPath;

    public TransferJournal(string logPath) => _logPath = logPath;

    public void AppendBegin(Guid txId, string fromId, string toId, decimal amount)
    {
        var line = string.Create(
            CultureInfo.InvariantCulture,
            $"BEGIN|{txId:N}|{fromId}|{toId}|{amount}\n");
        AppendAndFlush(line);
    }

    public void AppendCommit(Guid txId)
    {
        var line = string.Create(
            CultureInfo.InvariantCulture,
            $"COMMIT|{txId:N}\n");
        AppendAndFlush(line);
    }

    public IReadOnlyList<PendingTransfer> GetUncommittedTransfers()
    {
        if (!File.Exists(_logPath))
            return [];

        var begins = new Dictionary<string, PendingTransfer>();
        var committed = new HashSet<string>();

        foreach (var rawLine in File.ReadAllLines(_logPath))
        {
            if (string.IsNullOrWhiteSpace(rawLine)) continue;
            var parts = rawLine.Split('|');
            if (parts.Length < 2) continue;

            var op = parts[0];
            var txId = parts[1];

            if (op == "BEGIN" && parts.Length == 5)
            {
                var amount = decimal.Parse(parts[4], CultureInfo.InvariantCulture);
                begins[txId] = new PendingTransfer(txId, parts[2], parts[3], amount);
            }
            else if (op == "COMMIT")
            {
                committed.Add(txId);
            }
        }

        return begins
            .Where(kvp => !committed.Contains(kvp.Key))
            .Select(kvp => kvp.Value)
            .ToList();
    }

    private void AppendAndFlush(string line)
    {
        using var fs = new FileStream(
            _logPath,
            FileMode.Append,
            FileAccess.Write,
            FileShare.Read);

        var bytes = Encoding.UTF8.GetBytes(line);
        fs.Write(bytes, 0, bytes.Length);
        fs.Flush(flushToDisk: true); // Sikrer at logposten ikke blot bliver liggende i OS-cache
    }

    public sealed record PendingTransfer(string TxId, string FromId, string ToId, decimal Amount);
}