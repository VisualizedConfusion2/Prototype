namespace Prototype;

public sealed class WithdrawCommand : ICommand
{
    private readonly Account _account;
    private readonly decimal _amount;

    public WithdrawCommand(Account account, decimal amount)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        _account = account;
        _amount = amount;
    }

    public void Execute()
    {
        // Validering før ændring
        if (_account.Balance < _amount)
            throw new InsufficientFundsException(_account.Id);

        _account.Adjust(-_amount);
    }

    public void Undo() => _account.Adjust(_amount);
}

public sealed class DepositCommand : ICommand
{
    private readonly Account _account;
    private readonly decimal _amount;

    public DepositCommand(Account account, decimal amount)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        _account = account;
        _amount = amount;
    }

    public void Execute() => _account.Adjust(_amount);
    public void Undo() => _account.Adjust(-_amount);
}