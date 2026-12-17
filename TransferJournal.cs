using System.Globalization;
using System.Text;

namespace Prototype;

public sealed class TransferJournal
{
    private readonly string _logPath;

    public TransferJournal(string logPath) => _logPath = logPath;

    // BEGIN indeholder before image for begge konti, så recovery kan sætte dem tilbage
    public void AppendBegin(Guid txId, string fromId, string toId, decimal amount,
                            decimal fromBefore, decimal toBefore)
    {
        var line = string.Create(
            CultureInfo.InvariantCulture,
            $"BEGIN|{txId:N}|{fromId}|{toId}|{amount}|{fromBefore}|{toBefore}\n");
        AppendAndFlush(line);
    }

    public void AppendCommit(Guid txId)
    {
        var line = string.Create(
            CultureInfo.InvariantCulture,
            $"COMMIT|{txId:N}\n");
        AppendAndFlush(line);
    }

    public void AppendAbort(Guid txId)
    {
        var line = string.Create(
            CultureInfo.InvariantCulture,
            $"ABORT|{txId:N}\n");
        AppendAndFlush(line);
    }

    // Returnerer transaktioner, der har BEGIN men hverken COMMIT eller ABORT
    public IReadOnlyList<PendingTransfer> GetUncommittedTransfers()
    {
        if (!File.Exists(_logPath))
            return [];

        var begins = new Dictionary<string, PendingTransfer>();
        var closed = new HashSet<string>();

        foreach (var rawLine in File.ReadAllLines(_logPath))
        {
            if (string.IsNullOrWhiteSpace(rawLine)) continue;

            var parts = rawLine.Split('|');
            if (parts.Length < 2) continue;

            var op = parts[0];
            var txId = parts[1];

            if (op == "BEGIN" && parts.Length == 7)
            {
                begins[txId] = new PendingTransfer(
                    txId,
                    parts[2],
                    parts[3],
                    decimal.Parse(parts[4], CultureInfo.InvariantCulture),
                    decimal.Parse(parts[5], CultureInfo.InvariantCulture),
                    decimal.Parse(parts[6], CultureInfo.InvariantCulture));
            }
            else if (op == "COMMIT" || op == "ABORT")
            {
                closed.Add(txId);
            }
        }

        return begins
            .Where(kvp => !closed.Contains(kvp.Key))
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
        fs.Flush(flushToDisk: true); // Logposten skal være på disk, ikke kun i OS-cache
    }

    public sealed record PendingTransfer(
        string TxId,
        string FromId,
        string ToId,
        decimal Amount,
        decimal FromBefore,
        decimal ToBefore);
}