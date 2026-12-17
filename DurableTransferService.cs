namespace Prototype;

public sealed class DurableTransferService
{
    private readonly Lock _gate = new();
    private readonly AccountStateStore _store;
    private readonly TransferJournal? _journal;

    public DurableTransferService(AccountStateStore store, TransferJournal? journal)
    {
        _store = store;
        _journal = journal;
    }

    public void Recover(IDictionary<string, Account> accounts)
    {
        if (_journal is null) return;

        var pending = _journal.GetUncommittedTransfers();
        if (pending.Count == 0) return;

        lock (_gate)
        {
            foreach (var tx in pending)
            {
                if (!accounts.TryGetValue(tx.FromId, out var fromAccount) ||
                    !accounts.TryGetValue(tx.ToId, out var toAccount))
                {
                    continue;
                }

                // Simpel kompensation for prototype:
                // Hvis hævningen blev gemt på disk før crash, er fromAccount trukket tx.Amount,
                // mens toAccount endnu ikke har modtaget tx.Amount.
                // Vi kompenserer ved at føre tx.Amount tilbage til fromAccount.
                var expectedTotal = 2000m; // eller beregn ud fra kendt tilstand / gem før-saldo i loggen
                if (fromAccount.Balance + toAccount.Balance < expectedTotal)
                {
                    fromAccount.Adjust(tx.Amount);
                    _store.Save(accounts.Values);
                }

                // Markér som håndteret/afsluttet i loggen
                _journal.AppendCommit(Guid.ParseExact(tx.TxId, "N"));
            }
        }
    }

    public void Transfer(
        Account from,
        Account to,
        decimal amount,
        IDictionary<string, Account> allAccounts,
        bool failAfterWithdraw = false)
    {
        lock (_gate)
        {
            var txId = Guid.NewGuid();
            _journal?.AppendBegin(txId, from.Id, to.Id, amount);

            var transfer = new CompositeCommand(
                afterStepExecuted: stepIndex =>
                {
                    // 5a: Gem saldoerne efter hver operation
                    _store.Save(allAccounts.Values);

                    // Simuler hårdt crash lige efter hævningen (step 0) og før indbetalingen (step 1)
                    if (failAfterWithdraw && stepIndex == 0)
                    {
                        Environment.FailFast("Simuleret crash efter hævning og før indbetaling!");
                    }
                },
                new WithdrawCommand(from, amount),
                new DepositCommand(to, amount));

            transfer.Execute();
            _store.Save(allAccounts.Values);
            _journal?.AppendCommit(txId);
        }
    }
}