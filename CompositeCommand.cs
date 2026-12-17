namespace Prototype;

public sealed class CompositeCommand : ICommand
{
    private readonly IReadOnlyList<ICommand> _commands;
    private readonly Stack<ICommand> _executed = new();
    private readonly Action<int>? _afterStepExecuted;

    public CompositeCommand(Action<int>? afterStepExecuted, params ICommand[] commands)
    {
        _afterStepExecuted = afterStepExecuted;
        _commands = commands;
    }

    public CompositeCommand(params ICommand[] commands)
        : this(null, commands) { }

    public void Execute()
    {
        _executed.Clear();
        try
        {
            for (int i = 0; i < _commands.Count; i++)
            {
                var command = _commands[i];
                command.Execute();
                _executed.Push(command);
                _afterStepExecuted?.Invoke(i);
            }
        }
        catch (Exception ex)
        {
            try
            {
                Undo();
            }
            catch (Exception undoEx)
            {
                throw new AggregateException(
                    "Kompensation fejlede. Systemet kan være inkonsistent.", ex, undoEx);
            }
            throw;
        }
    }

    public void Undo()
    {
        while (_executed.Count > 0)
        {
            var command = _executed.Peek();
            command.Undo();
            _executed.Pop();
        }
    }
}