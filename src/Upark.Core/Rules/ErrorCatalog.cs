namespace Upark.Core.Rules;

/// <summary>A dónde debe llevar la interfaz cuando el servidor rechaza una acción.</summary>
public enum ErrorDestino
{
    Mensaje,            // solo mostrar el texto (toast / error en el campo)
    SesionExpirada,
    Bloqueado,          // «Reservas pausadas»
    Cerrado,            // «Estacionamiento cerrado»
    Conflicto,          // «Alguien reservó este cajón»
    LimiteReservas,     // «Ya tienes una reserva vigente»
    LlegadaError,       // «Ese no es tu cajón» / QR inválido
    LlegadaUbicacion,   // «No pudimos confirmar tu ubicación»
    PaseExpirada,
    SinConexion,
    Mantenimiento,
}

public sealed record UiError(string Codigo, string Mensaje, ErrorDestino Destino = ErrorDestino.Mensaje);

/// <summary>Excepción con el código que devolvió el servidor (el mensaje de las funciones SQL).</summary>
public class UparkException : Exception
{
    public string Codigo { get; }
    public UparkException(string codigo, string? detalle = null) : base(detalle ?? codigo) => Codigo = codigo;
}

public sealed class OfflineException : UparkException
{
    public OfflineException() : base("sin_conexion", "No hay conexión con el servidor.") { }
}

/// <summary>Traduce los códigos de error de las funciones SQL a mensajes en español y destino de pantalla.</summary>
public static class ErrorCatalog
{
    private static readonly Dictionary<string, UiError> Map = new()
    {
        ["no_autenticado"] = new("no_autenticado", "Tu sesión expiró. Vuelve a iniciar sesión.", ErrorDestino.SesionExpirada),
        ["usuario_bloqueado"] = new("usuario_bloqueado", "Tus reservas están pausadas por ahora.", ErrorDestino.Bloqueado),
        ["invitado_sin_reservas"] = new("invitado_sin_reservas", "Por ahora los invitados no pueden reservar. Acércate a la caseta."),
        ["vehiculo_invalido"] = new("vehiculo_invalido", "Elige un automóvil registrado en tu cuenta."),
        ["cajon_no_disponible"] = new("cajon_no_disponible", "Ese cajón ya no está disponible. Elige otro."),
        ["cajon_ocupado"] = new("cajon_ocupado", "Alguien reservó este cajón hace un instante.", ErrorDestino.Conflicto),
        ["ya_tienes_reserva"] = new("ya_tienes_reserva", "Ya tienes una reserva vigente.", ErrorDestino.LimiteReservas),
        ["fuera_de_horario"] = new("fuera_de_horario", "El estacionamiento está cerrado en ese horario.", ErrorDestino.Cerrado),
        ["fuera_de_anticipacion"] = new("fuera_de_anticipacion", "Esa hora queda fuera de la anticipación máxima para reservar."),
        ["excede_maximo"] = new("excede_maximo", "Superas el tiempo máximo por visita de esta sección. Elige menos tiempo."),
        ["duracion_invalida"] = new("duracion_invalida", "Elige una duración de al menos 15 minutos."),
        ["inicio_pasado"] = new("inicio_pasado", "Esa hora de inicio ya pasó. Elige otra."),
        ["qr_invalido"] = new("qr_invalido", "No reconocimos ese QR. Escanea el QR pegado en tu cajón.", ErrorDestino.LlegadaError),
        ["cajon_equivocado"] = new("cajon_equivocado", "Ese no es el cajón que reservaste.", ErrorDestino.LlegadaError),
        ["fuera_del_estacionamiento"] = new("fuera_del_estacionamiento", "No pudimos confirmar que estás en el estacionamiento.", ErrorDestino.LlegadaUbicacion),
        ["tolerancia_vencida"] = new("tolerancia_vencida", "Pasó el tiempo de tolerancia para llegar.", ErrorDestino.PaseExpirada),
        ["muy_temprano"] = new("muy_temprano", "Aún es pronto para confirmar tu llegada. Inténtalo unos minutos antes de tu hora."),
        ["limite_vehiculos"] = new("limite_vehiculos", "Ya guardaste el máximo de vehículos permitidos."),
        ["demasiados_reportes"] = new("demasiados_reportes", "Enviaste muchos reportes. Intenta de nuevo en un rato."),
        ["demasiados_intentos"] = new("demasiados_intentos", "Hiciste muchos intentos seguidos. Espera unos minutos."),
        ["reserva_invalida"] = new("reserva_invalida", "Esa reserva ya no está disponible para esta acción."),
        ["cajon_reservado_despues"] = new("cajon_reservado_despues", "No puedes extender: alguien reservó el cajón después de tu hora."),
        ["vehiculo_en_uso"] = new("vehiculo_en_uso", "No puedes eliminarlo: tiene una reserva vigente."),
        ["sin_cajones"] = new("sin_cajones", "No hay cajones libres en esta sección por ahora."),
        ["reautenticacion_requerida"] = new("reautenticacion_requerida", "Confirma tu contraseña para continuar."),
        ["solo_admin"] = new("solo_admin", "No tienes permiso para esta acción."),
        ["solo_personal"] = new("solo_personal", "No tienes permiso para esta acción."),
        ["valor_invalido"] = new("valor_invalido", "Ese valor no es válido."),
        ["clave_invalida"] = new("clave_invalida", "Ese ajuste no existe."),
        ["accion_invalida"] = new("accion_invalida", "Esa acción no es válida."),
        ["usuario_invalido"] = new("usuario_invalido", "No se puede aplicar a esa cuenta."),
        ["reporte_invalido"] = new("reporte_invalido", "Ese reporte ya no existe."),
        ["credenciales"] = new("credenciales", "Correo o contraseña incorrectos."),
        ["registro"] = new("registro", "No pudimos crear la cuenta. Revisa tus datos e intenta de nuevo."),
        ["reenvio"] = new("reenvio", "No pudimos reenviar el código. Intenta en un momento."),
        ["contrasena"] = new("contrasena", "No pudimos guardar la contraseña. Intenta de nuevo."),
        ["contrasena_debil"] = new("contrasena_debil", "Elige una contraseña más segura: 8 caracteres, mayúscula, minúscula y número."),
        ["codigo_incorrecto"] = new("codigo_incorrecto", "Código incorrecto. Revisa el número que te enviamos."),
        ["codigo_vencido"] = new("codigo_vencido", "Ese código venció. Pide uno nuevo."),
        ["sin_conexion"] = new("sin_conexion", "Sin conexión. Reintentaremos cuando vuelvas a estar en línea.", ErrorDestino.SinConexion),
    };

    public static readonly UiError Generico = new("desconocido", "Algo salió mal. Intenta de nuevo.");

    public static UiError Desde(string? codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo)) return Generico;
        return Map.TryGetValue(codigo.Trim(), out var e) ? e : Generico;
    }

    public static UiError Desde(Exception ex) => ex switch
    {
        OfflineException => Map["sin_conexion"],
        UparkException u => Desde(u.Codigo),
        HttpRequestException => Map["sin_conexion"],
        TaskCanceledException => Map["sin_conexion"],
        _ => Generico,
    };
}
