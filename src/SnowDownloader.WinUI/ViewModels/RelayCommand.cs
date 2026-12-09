using System.Windows.Input;

namespace SnowDownloader.WinUI.ViewModels;

/// <summary>Comando síncrono simples.</summary>
public sealed class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Func<object?, bool>? _canExecute;

    public RelayCommand(Action execute, Func<bool>? canExecute = null)
        : this(_ => execute(), canExecute is null ? null : _ => canExecute())
    {
    }

    public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;

    public void Execute(object? parameter) => _execute(parameter);

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>
/// Comando assíncrono (dispara e esquece; erros viram mensagem de status).
/// Trava de reentrância: enquanto uma execução está em andamento, novos
/// cliques são ignorados (CanExecute fica falso). Sem isso, um duplo clique
/// em "Colar e baixar" abria dois diálogos sobre o mesmo XamlRoot — o WinUI
/// só permite um ContentDialog por vez — e o app travava.
/// </summary>
public sealed class AsyncRelayCommand : ICommand
{
    private readonly Func<object?, Task> _execute;
    private readonly Func<object?, bool>? _canExecute;
    private readonly Action<Exception>? _onError;
    private bool _isExecuting;

    public AsyncRelayCommand(Func<Task> execute, Func<bool>? canExecute = null, Action<Exception>? onError = null)
        : this(_ => execute(), canExecute is null ? null : _ => canExecute(), onError)
    {
    }

    // Atalho usado pelos ViewModels: (tarefa, OnError) — sem ele o compilador
    // tentava encaixar o OnError no parâmetro canExecute (Func<bool>?) e falhava.
    public AsyncRelayCommand(Func<Task> execute, Action<Exception>? onError)
        : this(_ => execute(), null, onError)
    {
    }

    public AsyncRelayCommand(Func<object?, Task> execute, Func<object?, bool>? canExecute = null, Action<Exception>? onError = null)
    {
        _execute = execute;
        _canExecute = canExecute;
        _onError = onError;
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => !_isExecuting && (_canExecute?.Invoke(parameter) ?? true);

    public void Execute(object? parameter)
    {
        if (_isExecuting)
        {
            return;
        }

        _isExecuting = true;
        RaiseCanExecuteChanged();
        // Volta para o contexto de sincronização da UI para destravar o botão.
        var scheduler = SynchronizationContext.Current is null
            ? TaskScheduler.Default
            : TaskScheduler.FromCurrentSynchronizationContext();
        _ = _execute(parameter).ContinueWith(t =>
        {
            _isExecuting = false;
            RaiseCanExecuteChanged();
            if (t.Exception is not null)
            {
                _onError?.Invoke(t.Exception.InnerException ?? t.Exception);
            }
        }, scheduler);
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
