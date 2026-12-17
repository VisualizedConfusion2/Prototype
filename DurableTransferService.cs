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

    // Recovery sætter before image tilbage for hver åben transaktion.
    // Den globale lås betyder, at højst én transaktion kan være åben ved et crash.
    public void Recover(IDictionary<string, Account> accounts)
    {
        if (_journal is null) return;

        lock (_gate)
        {
            foreach (var tx in _journal.GetUncommittedTransfers())
            {
                if (accounts.TryGetValue(tx.FromId, out var from))
                    from.Restore(tx.FromBefore);

                if (accounts.TryGetValue(tx.ToId, out var to))
                    to.Restore(tx.ToBefore);

                _store.Save(accounts.Values);
                _journal.AppendAbort(Guid.ParseExact(tx.TxId, "N"));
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
            _journal?.AppendBegin(txId, from.Id, to.Id, amount, from.Balance, to.Balance);

            var transfer = new CompositeCommand(
                afterStepExecuted: stepIndex =>
                {
                    _store.Save(allAccounts.Values);

                    if (failAfterWithdraw && stepIndex == 0)
                        Environment.FailFast("Simuleret crash efter hævning og før indbetaling!");
                },
                new WithdrawCommand(from, amount),
                new DepositCommand(to, amount));

            try
            {
                transfer.Execute();
            }
            catch
            {
                // Rollback i hukommelsen skal også gemmes på disk, ellers divergerer de
                _store.Save(allAccounts.Values);
                _journal?.AppendAbort(txId);
                throw;
            }

            _store.Save(allAccounts.Values);
            _journal?.AppendCommit(txId);
        }
    }
}