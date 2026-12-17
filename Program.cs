namespace Prototype;

internal enum RunMode
{
    InMemoryScenarios,
    Crash5A,
    Recover5A,
    Crash5B,
    Recover5B
}

internal static class Program
{
    // hardcoded værdi der kan skiftes hurtigt til pro
    private static readonly RunMode Mode = RunMode.Crash5B;

    private const string File5A = "balances-5a.json";
    private const string Balances5B = "balances-5b.json";
    private const string Journal5B = "wal-5b.log";

    private static void Main()
    {
        switch (Mode)
        {
            case RunMode.InMemoryScenarios:
                RunInMemoryScenarios();
                break;

            case RunMode.Crash5A:
                RunCrash5A();
                break;

            case RunMode.Recover5A:
                RunRecover5A();
                break;

            case RunMode.Crash5B:
                RunCrash5B();
                break;

            case RunMode.Recover5B:
                RunRecover5B();
                break;
        }
    }

    private static void RunCrash5A()
    {
        if (File.Exists(File5A)) File.Delete(File5A);

        var store = new AccountStateStore(File5A);
        var accounts = store.LoadOrCreate(("A", 1000m), ("B", 1000m));
        var service = new DurableTransferService(store, journal: null);

        Console.WriteLine($"[5a-crash] Start: A={accounts["A"].Balance}, B={accounts["B"].Balance}");
        service.Transfer(accounts["A"], accounts["B"], 100m, accounts, failAfterWithdraw: true);
    }

    private static void RunRecover5A()
    {
        var store = new AccountStateStore(File5A);
        var accounts = store.LoadOrCreate(("A", 1000m), ("B", 1000m));

        var a = accounts["A"].Balance;
        var b = accounts["B"].Balance;
        Console.WriteLine($"[5a-recover] Efter genstart: A={a}, B={b}, Sum={a + b} (forventet sum: 2000)");
    }

    private static void RunCrash5B()
    {
        if (File.Exists(Balances5B)) File.Delete(Balances5B);
        if (File.Exists(Journal5B)) File.Delete(Journal5B);

        var store = new AccountStateStore(Balances5B);
        var journal = new TransferJournal(Journal5B);
        var accounts = store.LoadOrCreate(("A", 1000m), ("B", 1000m));
        var service = new DurableTransferService(store, journal);

        Console.WriteLine($"[5b-crash] Start: A={accounts["A"].Balance}, B={accounts["B"].Balance}");
        service.Transfer(accounts["A"], accounts["B"], 100m, accounts, failAfterWithdraw: true);
    }

    private static void RunRecover5B()
    {
        var store = new AccountStateStore(Balances5B);
        var journal = new TransferJournal(Journal5B);
        var accounts = store.LoadOrCreate(("A", 1000m), ("B", 1000m));
        var service = new DurableTransferService(store, journal);

        service.Recover(accounts);

        var a = accounts["A"].Balance;
        var b = accounts["B"].Balance;
        Console.WriteLine($"[5b-recover] Efter recovery: A={a}, B={b}, Sum={a + b}");
    }

    private static void RunInMemoryScenarios()
    {
        Scenario1_NormalTransfer();
        Scenario2_RollbackAfterFailure();
        Scenario3_FailureInCompensation();
        Scenario4_InvariantSequential();
        Scenario5_Concurrency(useLock: false);
        Scenario5_Concurrency(useLock: true);
    }

    // Eksperiment 1a: normal gennemførelse
    private static void Scenario1_NormalTransfer()
    {
        var a = new Account("A", 500);
        var b = new Account("B", 200);
        new TransferService().Transfer(a, b, 100, useLock: true);
        Console.WriteLine($"[1] Normal: A={a.Balance}, B={b.Balance}");
    }

    // Eksperiment 1b: fejl i anden operation, første rulles tilbage
    private static void Scenario2_RollbackAfterFailure()
    {
        var c = new Account("C", 500);
        var command = new CompositeCommand(new WithdrawCommand(c, 100), new FailingCommand());
        try { command.Execute(); }
        catch (InvalidOperationException) { }
        Console.WriteLine($"[2] Rollback: C={c.Balance}");
    }

    // Eksperiment 2: fejl i selve kompensationen
    private static void Scenario3_FailureInCompensation()
    {
        var d = new Account("D", 500);
        var command = new CompositeCommand(
            new WithdrawCommand(d, 100),
            new BrokenUndoCommand(),
            new FailingCommand());
        try { command.Execute(); }
        catch (AggregateException ex)
        {
            Console.WriteLine($"[3] {ex.Message} D={d.Balance}");
        }
    }

    // Eksperiment 3: invariant, summen af saldi skal være konstant
    private static void Scenario4_InvariantSequential()
    {
        var accounts = Enumerable.Range(1, 10).Select(i => new Account($"K{i}", 1000)).ToArray();
        decimal expectedSum = accounts.Sum(x => x.Balance);
        var service = new TransferService();
        var rnd = new Random(42);
        int violations = 0;

        for (int i = 0; i < 1000; i++)
        {
            var from = accounts[rnd.Next(accounts.Length)];
            var to = accounts[rnd.Next(accounts.Length)];
            if (from == to) continue;

            try { service.Transfer(from, to, rnd.Next(1, 300), useLock: true); }
            catch (InsufficientFundsException) { }

            if (accounts.Sum(x => x.Balance) != expectedSum) violations++;
        }
        Console.WriteLine($"[4] Invariant brudt {violations} gange ud af 1000 (forventet 0)");
    }

    // Eksperiment 4: samtidige overførsler med og uden lock
    private static void Scenario5_Concurrency(bool useLock)
    {
        const int runs = 200;
        int broken = 0;
        var service = new TransferService();

        for (int r = 0; r < runs; r++)
        {
            var a = new Account("A", 1000);
            var b = new Account("B", 1000);

            var tasks = Enumerable.Range(0, 100)
                .Select(_ => Task.Run(() =>
                {
                    try { service.Transfer(a, b, 1, useLock); }
                    catch (InsufficientFundsException) { }
                }))
                .ToArray();

            Task.WaitAll(tasks);

            if (a.Balance + b.Balance != 2000 || a.Balance < 0) broken++;
        }
        Console.WriteLine($"[5] Lock={useLock}: invariant brudt i {broken} af {runs} kørsler");
    }
}