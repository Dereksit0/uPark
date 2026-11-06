using Microsoft.AspNetCore.Components;
using Upark.Core.Abstractions;
using Upark.Core.Rules;
using Upark.Shared.Services;

namespace Upark.Shared.Pages;

/// <summary>Base de las pantallas: servicios comunes y manejo uniforme de errores del servidor.</summary>
public abstract class UparkPage : ComponentBase, IDisposable
{
    [Inject] protected NavigationManager Nav { get; set; } = default!;
    [Inject] protected AppState State { get; set; } = default!;
    [Inject] protected IUparkApi Api { get; set; } = default!;
    [Inject] protected IAuthService Auth { get; set; } = default!;
    [Inject] protected ToastService Toasts { get; set; } = default!;
    [Inject] protected IClock Clock { get; set; } = default!;

    protected bool Cargando { get; set; }
    protected UiError? Error { get; set; }
    private bool _suscrito;

    /// <summary>Ejecuta una acción; si falla traduce el error y aplica el destino por defecto (toast / sesión expirada).</summary>
    protected async Task<bool> Run(Func<Task> accion, Func<UiError, bool>? alFallar = null)
    {
        try
        {
            await accion();
            return true;
        }
        catch (Exception ex) when (ex is UparkException or HttpRequestException or TaskCanceledException)
        {
            var e = ErrorCatalog.Desde(ex);
            Error = e;
            if (alFallar is not null && alFallar(e)) return false;
            Manejar(e);
            return false;
        }
    }

    protected void Manejar(UiError e)
    {
        switch (e.Destino)
        {
            case ErrorDestino.SesionExpirada:
                Nav.NavigateTo("/sesion-expirada");
                break;
            default:
                Toasts.Error(e.Mensaje);
                break;
        }
    }

    /// <summary>Se suscribe a cambios globales (conexión, avisos, perfil) para volver a pintar.</summary>
    protected void EscucharEstado()
    {
        if (_suscrito) return;
        _suscrito = true;
        State.Changed += OnStateChanged;
    }

    private void OnStateChanged() => _ = InvokeAsync(StateHasChanged);

    protected string Hora(DateTimeOffset t) => MxTime.Hora(t);

    public virtual void Dispose()
    {
        if (_suscrito) State.Changed -= OnStateChanged;
        GC.SuppressFinalize(this);
    }
}
