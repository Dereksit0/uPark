namespace Upark.App.Platform;

/// <summary>
/// Permite que getUserMedia (cámara para leer el QR) funcione dentro del BlazorWebView.
/// Android: hay que conceder la solicitud del WebView después de obtener el permiso nativo CAMERA.
/// Windows (WebView2): el propio control muestra el diálogo de permiso.
/// </summary>
public static class WebViewPermissions
{
    public static void Configure()
    {
#if ANDROID
        Microsoft.AspNetCore.Components.WebView.Maui.BlazorWebViewHandler.BlazorWebViewMapper.AppendToMapping("UparkCamara", (handler, view) =>
        {
            handler.PlatformView.Settings.MediaPlaybackRequiresUserGesture = false;
            handler.PlatformView.SetWebChromeClient(new UparkChromeClient());
        });
#endif
    }
}

#if ANDROID
internal sealed class UparkChromeClient : Android.Webkit.WebChromeClient
{
    public override void OnPermissionRequest(Android.Webkit.PermissionRequest? request)
    {
        if (request is null) return;
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            var quiereCamara = request.GetResources()?.Contains(Android.Webkit.PermissionRequest.ResourceVideoCapture) == true;
            if (quiereCamara)
            {
                var st = await Permissions.CheckStatusAsync<Permissions.Camera>();
                if (st != PermissionStatus.Granted) st = await Permissions.RequestAsync<Permissions.Camera>();
                if (st != PermissionStatus.Granted) { request.Deny(); return; }
                request.Grant(new[] { Android.Webkit.PermissionRequest.ResourceVideoCapture });
                return;
            }
            request.Deny(); // solo se concede la cámara; nada de micrófono ni otros recursos
        });
    }
}
#endif
