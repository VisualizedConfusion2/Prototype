namespace Prototype;

public sealed class TransferService
{
    // Et privat låseobjekt til alle overførsler (grov lås, men enkel at forstå)
    private readonly Lock _gate = new();

    public void Transfer(Account from, Account to, decimal amount, bool useLock)
    {
        // Ny instans pr. kald så den udførte-stak ikke deles mellem tråde
        var transfer = new CompositeCommand(
            new WithdrawCommand(from, amount),
            new DepositCommand(to, amount));

        if (useLock)
        {
            lock (_gate)
            {
                transfer.Execute();
            }
        }
        else
        {
            transfer.Execute();
        }
    }
}