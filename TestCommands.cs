namespace Prototype;

// Kommandoer der bevidst fejler, bruges kun i testene
public sealed class FailingCommand : ICommand
{
    public void Execute() => throw new InvalidOperationException("Simuleret fejl i operation 2.");
    public void Undo() { }
}

public sealed class BrokenUndoCommand : ICommand
{
    public void Execute() { }
    public void Undo() => throw new InvalidOperationException("Simuleret fejl i kompensation.");
}