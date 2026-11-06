namespace Upark.Shared.Services;

public enum ToastKind { Info, Exito, Error }

public sealed record ToastMessage(Guid Id, string Texto, ToastKind Tipo);

/// <summary>Avisos breves (toast). El host se pinta en los layouts con role="status".</summary>
public sealed class ToastService
{
    public event Action? Changed;
    private readonly List<ToastMessage> _items = new();
    public IReadOnlyList<ToastMessage> Items => _items;

    public void Show(string texto, ToastKind tipo = ToastKind.Info, int ms = 4500)
    {
        var t = new ToastMessage(Guid.NewGuid(), texto, tipo);
        _items.Add(t);
        Changed?.Invoke();
        _ = Task.Delay(ms).ContinueWith(_ => Dismiss(t.Id), TaskScheduler.Default);
    }

    public void Error(string texto) => Show(texto, ToastKind.Error, 6000);
    public void Success(string texto) => Show(texto, ToastKind.Exito);

    public void Dismiss(Guid id)
    {
        if (_items.RemoveAll(t => t.Id == id) > 0) Changed?.Invoke();
    }
}
