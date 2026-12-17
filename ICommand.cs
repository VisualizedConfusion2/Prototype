namespace Prototype;

public interface ICommand
{
    // Validerer først og ændrer derefter. Hvis validering fejler, må intet være ændret.
    void Execute();

    // Kompenserer en tidligere udført Execute().
    void Undo();
}

public sealed class InsufficientFundsException : Exception
{
    public InsufficientFundsException(string accountId)
        : base($"Konto {accountId} har ikke tilstrækkelig saldo.") { }
}