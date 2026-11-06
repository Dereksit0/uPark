using Upark.Core.Abstractions;

namespace Upark.Shared.Services;

/// <summary>
/// Recuerda el correo durante los flujos de verificación y recuperación (sobrevive a una recarga de página).
/// Solo guarda el correo, nunca contraseñas ni códigos.
/// </summary>
public sealed class FlowState
{
    private const string PendingKey = "flow:pending-email";
    private const string RecoveryKey = "flow:recovery-email";
    private readonly ICacheStore _store;

    public FlowState(ICacheStore store) => _store = store;

    public Task<string?> GetPendingEmailAsync() => _store.GetAsync(PendingKey);
    public Task SetPendingEmailAsync(string email) => _store.SetAsync(PendingKey, email);
    public Task ClearPendingEmailAsync() => _store.RemoveAsync(PendingKey);

    public Task<string?> GetRecoveryEmailAsync() => _store.GetAsync(RecoveryKey);
    public Task SetRecoveryEmailAsync(string email) => _store.SetAsync(RecoveryKey, email);
    public Task ClearRecoveryEmailAsync() => _store.RemoveAsync(RecoveryKey);
}
