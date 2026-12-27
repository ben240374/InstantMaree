using Android.Content;
using Android.Print;
using Android.Webkit;
using AndroidWebView = Android.Webkit.WebView;

namespace InstantMaree.App.Services;

/// <summary>
/// Impression par le service d'Android : toute imprimante qu'il connaît, ou un PDF.
/// La page est mise en forme par une vue web invisible.
/// </summary>
public static class CalendarPrinter
{
    /// <summary>Gardée jusqu'à l'impression suivante : libérée trop tôt, elle donnerait une page blanche.</summary>
    private static AndroidWebView? _view;

    public static bool Print(string html, string jobName)
    {
        if (Platform.CurrentActivity is not { } activity
            || activity.GetSystemService(Context.PrintService) is not PrintManager manager)
        {
            return false;
        }

        _view?.Destroy();
        _view = new AndroidWebView(activity);
        _view.SetWebViewClient(new Printer(manager, jobName));
        _view.LoadDataWithBaseURL(null, html, "text/html", "utf-8", null);
        return true;
    }

    private sealed class Printer(PrintManager manager, string jobName) : WebViewClient
    {
        private bool _printed;

        public override void OnPageFinished(AndroidWebView? view, string? url)
        {
            if (_printed || view is null)
            {
                return;
            }

            _printed = true;
            using var attributes = new PrintAttributes.Builder();
            attributes.SetMediaSize(PrintAttributes.MediaSize.IsoA4!);
            manager.Print(jobName, view.CreatePrintDocumentAdapter(jobName), attributes.Build());
        }
    }
}
