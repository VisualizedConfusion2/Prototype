namespace Prototype;

internal enum RunMode
{
    InMemoryScenarios,
    Concurrency,
    Crash5A,
    Recover5A,
    Crash5B,
    Recover5B
}

internal static class Program
{
    // Standard hvis der ikke gives et argument, fx: dotnet run -- Concurrency
    private static readonly RunMode DefaultMode = RunMode.Concurrency;

    private const string File5A = "balances-5a.json";
    private const string Balances5B = "balances-5b.json";
    private const string Journal5B = "wal-5b.log";

    private static void Main(string[] args)
    {
        var mode = args.Length > 0
            ? Enum.Parse<RunMode>(args[0], ignoreCase: true)
            : DefaultMode;

        switch (mode)
        {
            case RunMode.InMemoryScenarios:
                RunInMemoryScenarios();
                break;

            case RunMode.Concurrency:
                RunConcurrency();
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

    private static void RunConcurrency()
    {
        // Eksperiment 4 (original, 1000 kr. pr. konto, 6 serier af 200 kørsler)
        Scenario5_Concurrency(useLock: false);
        Scenario5_Concurrency(useLock: true);

        // Eksperiment 4b (ny): lav saldo, så InsufficientFunds-tjekket bliver udfordret
        Scenario6_LowBalance(useLock: false, startTogether: false);
        Scenario6_LowBalance(useLock: true, startTogether: false);
        Scenario6_LowBalance(useLock: false, startTogether: true);
        Scenario6_LowBalance(useLock: true, startTogether: true);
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

    // Eksperiment 4: samtidige overførsler med og uden lock, 6 serier af 200 kørsler
    private static void Scenario5_Concurrency(bool useLock)
    {
        const int series = 6;
        const int runsPerSeries = 200;
        var service = new TransferService();

        int brokenTotal = 0;
        int negativeTotal = 0;
        var brokenPerSeries = new List<int>();

        for (int s = 0; s < series; s++)
        {
            int broken = 0;

            for (int r = 0; r < runsPerSeries; r++)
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

                bool sumBroken = a.Balance + b.Balance != 2000;
                bool negative = a.Balance < 0 || b.Balance < 0;
                if (sumBroken) broken++;
                if (negative) negativeTotal++;
            }

            brokenPerSeries.Add(broken);
            brokenTotal += broken;
        }

        Console.WriteLine(
            $"[5] Lock={useLock}: invariant brudt i {brokenTotal} af {series * runsPerSeries} kørsler " +
            $"(pr. serie: {string.Join(", ", brokenPerSeries)}), negative saldi: {negativeTotal}");
    }

    // Eksperiment 4b: lav saldo. A har 50 kr., der gøres 100 forsøg á 1 kr.,
    // så højst 50 må lykkes. Hvis check-then-act fejler, lykkes flere end 50,
    // og A kan blive negativ.
    private static void Scenario6_LowBalance(bool useLock, bool startTogether)
    {
        const int series = 6;
        const int runsPerSeries = 200;
        const int tasksPerRun = 100;
        const int startBalance = 50;
        var service = new TransferService();

        int runs = 0;
        int negativeRuns = 0;
        int overdrawnRuns = 0;
        int sumBrokenRuns = 0;
        int maxSuccessesPerRun = 0;
        decimal minA = decimal.MaxValue;

        for (int s = 0; s < series; s++)
        {
            for (int r = 0; r < runsPerSeries; r++)
            {
                var a = new Account("A", startBalance);
                var b = new Account("B", 0);
                var gate = new ManualResetEventSlim(false);
                int ok = 0;

                var tasks = Enumerable.Range(0, tasksPerRun)
                    .Select(_ => Task.Run(() =>
                    {
                        if (startTogether) gate.Wait();
                        try
                        {
                            service.Transfer(a, b, 1, useLock);
                            Interlocked.Increment(ref ok);
                        }
                        catch (InsufficientFundsException) { }
                    }))
                    .ToArray();

                gate.Set();
                Task.WaitAll(tasks);

                runs++;
                if (a.Balance < 0) negativeRuns++;
                if (ok > startBalance) overdrawnRuns++;
                if (a.Balance + b.Balance != startBalance) sumBrokenRuns++;
                if (a.Balance < minA) minA = a.Balance;
                if (ok > maxSuccessesPerRun) maxSuccessesPerRun = ok;
            }
        }

        Console.WriteLine(
            $"[6] Lock={useLock}, startTogether={startTogether}: " +
            $"negativ saldo i {negativeRuns} af {runs} kørsler, " +
            $"flere end {startBalance} gennemførte i {overdrawnRuns}, " +
            $"sum brudt i {sumBrokenRuns}, min. saldo A={minA}, " +
            $"max. gennemførte pr. kørsel={maxSuccessesPerRun} (forventet {startBalance})");
    }
}