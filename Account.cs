namespace Prototype;

public sealed class Account
{
    public Account(string id, decimal openingBalance)
    {
        Id = id;
        Balance = openingBalance;
    }

    public string Id { get; }
    public decimal Balance { get; private set; }

    // Ændrer kun saldoen. Validering ligger i kommandoerne.
    internal void Adjust(decimal delta) => Balance += delta;

    // Sætter saldoen tilbage til before image. Bruges kun af recovery.
    internal void Restore(decimal balance) => Balance = balance;
}