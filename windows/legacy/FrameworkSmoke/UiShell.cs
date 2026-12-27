using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using Microsoft.Win32;
using MoldSign.Core;
using Fields = System.Collections.Generic.Dictionary<string, object>;
using Forms = System.Windows.Forms;
using static MoldSign.Legacy.TextCatalog;

namespace MoldSign.Legacy.FrameworkSmoke
{
    internal static partial class Program
    {
        private static int CheckAppUiShell()
        {
            using var journey = new MainWindow.ShellJourney();
            using var limit = new System.Threading.Timer(_ =>
            {
                Console.Error.WriteLine("APP_UI_SHELL FAIL TIMEOUT " + journey.Stage);
                Environment.Exit(124);
            }, null, 120000, Timeout.Infinite);
            try
            {
                var manifest = (Fields)Load("manifest.json")["files"];
                var pdf = Convert.FromBase64String((string)((Fields)manifest["object-streams"])["pdfBase64"]);
                var card = LegacyCardDetails.FromDer(Issue(82, "Shell", false).Cert.GetEncoded());
                journey.Run(pdf, card);
                Console.WriteLine("APP_UI_SHELL PASS ACTIVATION QUEUE MODAL SESSION SHORTCUTS TRAY QUIT");
                return 0;
            }
            catch (Exception)
            {
                Console.Error.WriteLine("APP_UI_SHELL FAIL " + journey.Stage);
                return 1;
            }
        }
    }
}

namespace MoldSign.Legacy
{
    // FrameworkSmoke compiles the App sources alongside this partial. The shipped
    // App project never compiles this file, nor does a live activation enter here.
    internal sealed partial class MainWindow
    {
        internal sealed class ShellJourney : HttpMessageHandler
        {
            private readonly string _folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            private int _connections, _requests, _polls;
            private MainWindow _window = null!;
            internal string Stage { get; private set; } = "FIXTURE";

            private static void Expect(bool condition)
            {
                if (!condition) throw new InvalidOperationException();
            }

            private Exception UnexpectedDevice()
            {
                Interlocked.Increment(ref _connections);
                return new InvalidOperationException();
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Interlocked.Increment(ref _requests);
                throw new InvalidOperationException();
            }

            private MainWindow NewWindow(HttpClient network)
            {
                var service = new LegacySigningService(_ => throw UnexpectedDevice(), new TrustServices(network),
                    [], [], _ => throw UnexpectedDevice())
                {
                    IdentityConnect = _ => throw UnexpectedDevice(),
                    PinConnect = _ => throw UnexpectedDevice()
                };
                var options = new AppPreferences { Language = "en", Theme = "light", OutputDirectory = _folder };
                return new MainWindow(service, () =>
                {
                    Interlocked.Increment(ref _polls);
                    return Array.Empty<ReaderStatus>();
                }, options, DocumentHistory.InMemory());
            }

            internal void Run(byte[] pdf, LegacyCardDetails card)
            {
                using var network = new HttpClient(this, disposeHandler: false);
                var input = Path.Combine(_folder, "Shell.pdf");
                Directory.CreateDirectory(_folder);
                try
                {
                    WriteFixture(input, pdf);
                    Stage = "START";
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    _window = NewWindow(network);
                    var started = false;
                    var passed = false;
                    app.DispatcherUnhandledException += (_, e) =>
                    {
                        e.Handled = true;
                        app.Shutdown(1);
                    };
                    _window.ContentRendered += async (_, _) =>
                    {
                        if (started) return;
                        started = true;
                        try
                        {
                            await UntilAsync(() => Volatile.Read(ref _polls) > 0);
                            Isolated(_window);
                            // No NotifyIcon, tray registration, clipboard or native picker.
                            using var menu = _window.BuildTrayMenu();
                            Activation();
                            await QueueAsync(input);
                            await GatesAsync(menu, card);
                            await SessionAsync();
                            await ShortcutsAsync();
                            Tray(menu);
                            EndSessionWhileBusy(network);
                            await QuitAsync(menu);
                            Stage = "ISOLATION";
                            Isolated(_window);
                            Expect(_window._history.SavedOutputs().Count == 0 && File.ReadAllBytes(input).SequenceEqual(pdf));
                            passed = true;
                        }
                        catch (Exception) { passed = false; }
                        finally { if (!app.Dispatcher.HasShutdownStarted) app.Shutdown(passed ? 0 : 1); }
                    };
                    Expect(app.Run(_window) == 0 && passed);
                    Stage = "CLEANUP";
                }
                finally
                {
                    File.Delete(input);
                    Directory.Delete(_folder);
                }
            }

            private static void WriteFixture(string path, byte[] data)
            {
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                file.Write(data, 0, data.Length);
            }

            private void Isolated(MainWindow window)
            {
                Expect(window._preview && window._tray == null && window._trayIcon == null &&
                    window._mcp == null && window._bridge == null && window._service.PinVault == null);
                // A phone controller can load pairings before the first radio request.
                Expect(!window._sign.UsesPhone && window._sign.Phone == null);
                Expect(Volatile.Read(ref _connections) == 0 && Volatile.Read(ref _requests) == 0);
            }

            private static async Task UntilAsync(Func<bool> predicate)
            {
                var started = Stopwatch.StartNew();
                while (!predicate())
                {
                    if (started.Elapsed > TimeSpan.FromSeconds(20)) throw new TimeoutException();
                    await Task.Delay(40);
                }
            }

            private static ActivationRequest Request(params string[] args)
            {
                var request = ActivationRequest.Parse(args) ?? throw new InvalidOperationException();
                if (request.Action == ActivationAction.Autostart) return request;
                var message = request.Encode();
                return ActivationRequest.Decode(message, message.Length) ?? throw new InvalidOperationException();
            }

            private void Send(params string[] args) => _window.DispatchActivation(Request(args));

            private void Activation()
            {
                Stage = "PREVIEW_GUARDS";
                var window = _window;
                window.HandleActivation(Request("--settings"));
                Expect(!window.BeginExternalReview() && !window.BeginExternalReview("browser"));
                Expect(!window.EnsureBridge() && window._shell.Current == "sign" && window._activationPump == null);
                Stage = "ACTIVATION";
                window.Hide();
                Send("--autostart");
                Expect(!window.IsVisible);
                Send("--show");
                Expect(window.IsVisible && window._shell.Current == "sign");
                window.WindowState = System.Windows.WindowState.Minimized;
                Send("--documents");
                Expect(window.WindowState == System.Windows.WindowState.Normal && window._shell.Current == "documents");
                Send("--card");
                Expect(window._shell.Current == "documents");
                window._preferences.OpenOnCard = true;
                Send("--card");
                Expect(window._shell.Current == "sign");
                Send("--browser");
                window._preferences.OpenOnCard = false;
                using var identity = new CancellationTokenSource();
                window._readerIdentity = identity;
                try
                {
                    Send("--card");
                    Expect(identity.IsCancellationRequested && window._shell.Current == "browser");
                }
                finally { window._readerIdentity = null; }
            }

            private async Task QueueAsync(string path)
            {
                Stage = "BUSY_QUEUE";
                var window = _window;
                Expect(window.TryAcquireReview("browser") && window._busy && !window._sign.Footer.IsEnabled);
                Expect(!window.TryAcquireReview("mcp") && window._externalOwner == "browser");
                Expect(!await KeyPressAsync(Key.D1) && window._shell.Current == "browser");
                var visited = new List<string>();
                window._shell.Navigated += visited.Add;
                try
                {
                    Send("--sign", path, path);
                    Send("--verify", path);
                    for (var i = 0; i < 7; i++)
                    {
                        Send("--browser");
                        Send("--documents");
                    }
                    Send("--settings"); // Beyond the 16-entry queue.
                    Expect(window._activations.Count == 16 && window._activationPump?.IsEnabled == true);
                    Expect(window._sign.CaptureQueue().Count == 0 && visited.Count == 0);
                    window.DrainActivations();
                    Expect(window._activations.Count == 16);
                    window.EndExternalReview();
                    Expect(!window._busy && window._externalOwner == null && window._sign.Footer.IsEnabled);
                    Stage = "TIMER_DRAIN";
                    await UntilAsync(() => window._activations.Count == 0);
                    var expected = new[] { "sign", "verify" }.Concat(Enumerable.Range(0, 7)
                        .SelectMany(_ => new[] { "browser", "documents" }));
                    Expect(visited.SequenceEqual(expected) && window._activationPump?.IsEnabled == false);
                    Expect(window._sign.CaptureQueue().Single().Path == path);
                    Stage = "VERIFY_INPUT";
                    await UntilAsync(() => window._history.Entries().Count == 1);
                    var report = window._history.Entries().Single();
                    Expect(report.InputPath == path && report.Format == "PDF" && report.Outcome == "Fără semnături");
                }
                finally { window._shell.Navigated -= visited.Add; }
            }

            private async Task GatesAsync(Forms.ContextMenu menu, LegacyCardDetails card)
            {
                Stage = "DISABLED";
                var window = _window;
                window.IsEnabled = false;
                try
                {
                    Send("--browser");
                    Expect(!window.TryAcquireReview("mcp") && window._shell.Current == "documents");
                }
                finally { window.IsEnabled = true; }
                await UntilAsync(() => window._shell.Current == "browser");
                Stage = "APPROVING";
                window._approving = true;
                try
                {
                    Send("--verify");
                    Expect(!window.TryAcquireReview("mcp") && !await KeyPressAsync(Key.D1));
                    QuitItem(menu).PerformClick();
                    Expect(!window._quitting && window._activations.Count == 1);
                }
                finally { window._approving = false; }
                await UntilAsync(() => window._shell.Current == "verify");

                Stage = "MODAL";
                async Task InspectAsync()
                {
                    await Task.Delay(40);
                    await UntilAsync(() => window.OwnedWindows.OfType<Window>().Any(w => w.IsVisible && w.IsLoaded));
                    var dialog = window.OwnedWindows.OfType<Window>().Single(w => w.IsVisible);
                    try
                    {
                        Expect(AutomationProperties.GetAutomationId(dialog) == "CardDetailsDialog");
                        Expect(!window.TryAcquireReview("browser"));
                        Send("--settings");
                        QuitItem(menu).PerformClick();
                        Expect(!window._quitting && window._shell.Current == "verify" && window._activations.Count == 1);
                    }
                    finally { if (dialog.IsVisible) dialog.Close(); }
                }
                var observer = InspectAsync();
                window.ShowCard(card, connected: false);
                await observer;
                await UntilAsync(() => window._shell.Current == "settings" && window._activations.Count == 0);
            }

            private async Task SessionAsync()
            {
                Stage = "LOCK";
                var window = _window;
                using var identity = new CancellationTokenSource();
                window._readerIdentity = identity;
                try
                {
                    window.SessionChanged(window, new SessionSwitchEventArgs(SessionSwitchReason.SessionLock));
                    await UntilAsync(() => window._sessionLocked);
                    Expect(identity.IsCancellationRequested);
                }
                finally { window._readerIdentity = null; }
                Expect(!window.TryAcquireReview("browser"));
                window._preferences.OpenOnCard = true;
                Send("--card");
                Send("--documents");
                window.DrainActivations();
                Expect(window._shell.Current == "settings" && window._activations.Count == 1 && !window._resumeBridge);
                Stage = "UNLOCK";
                window.SessionChanged(window, new SessionSwitchEventArgs(SessionSwitchReason.SessionUnlock));
                await UntilAsync(() => !window._sessionLocked);
                Expect(window._shell.Current == "documents" && window._activations.Count == 0);
                Isolated(window);
            }

            private async Task<bool> KeyPressAsync(Key key, ModifierKeys modifiers = ModifierKeys.Control)
            {
                var source = PresentationSource.FromVisual(_window) ?? throw new InvalidOperationException();
                var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                await _window.HandleShortcutAsync(args, modifiers);
                return args.Handled;
            }

            private async Task ShortcutsAsync()
            {
                Stage = "SHORTCUTS";
                var source = PresentationSource.FromVisual(_window) ?? throw new InvalidOperationException();
                var ignored = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, Key.None)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                var page = _window._shell.Current;
                _window.RaiseEvent(ignored);
                Expect(!ignored.Handled && _window._shell.Current == page);
                Expect(!await KeyPressAsync(Key.D1, ModifierKeys.None));
                Expect(!await KeyPressAsync(Key.D1, ModifierKeys.Control | ModifierKeys.Shift));
                Expect(_window._shell.Current == "documents");
                Expect(await KeyPressAsync(Key.D1) && _window._shell.Current == "sign");
                Expect(await KeyPressAsync(Key.NumPad2) && _window._shell.Current == "verify");
                Expect(await KeyPressAsync(Key.D3) && _window._shell.Current == "documents");
                Expect(await KeyPressAsync(Key.NumPad4) && _window._shell.Current == "browser");
                Expect(await KeyPressAsync(Key.D5) && _window._shell.Current == "settings");
                Expect(await KeyPressAsync(Key.L) && _window._shell.Current == "browser");
            }

            private static Forms.MenuItem QuitItem(Forms.ContextMenu menu) =>
                menu.MenuItems.Cast<Forms.MenuItem>().Single(item => item.Text == Get("Tray_Quit"));

            private void Tray(Forms.ContextMenu menu)
            {
                Stage = "TRAY";
                var window = _window;
                var closing = new CancelEventArgs();
                window.CloseOrHide(closing, hasVisibleTray: true);
                Expect(closing.Cancel && !window.IsVisible && !window._quitting);
                var pages = new[] { "sign", "verify", "documents", "browser", "settings" };
                var labels = new[] { "NavSign.Content", "NavVerify.Content", "NavActivity.Content", "ui_browser", "SettingsPageTitle.Text" };
                for (var i = 0; i < pages.Length; i++)
                {
                    var item = menu.MenuItems[i];
                    Expect(item.Text == Get(labels[i]));
                    item.PerformClick();
                    Expect(window.IsVisible && window._shell.Current == pages[i]);
                }
                Isolated(window);
            }

            private void EndSessionWhileBusy(HttpClient network)
            {
                Stage = "LOGOFF";
                var window = NewWindow(network);
                window.Show();
                using var identity = new CancellationTokenSource();
                window._readerIdentity = identity;
                try
                {
                    window.SetBusy(true);
                    window.EndSession();
                    Expect(window._endingSession && window._quitting && identity.IsCancellationRequested);
                    window.Close();
                    Expect(window._closed && !window.IsVisible);
                    Isolated(window);
                }
                finally { window._readerIdentity = null; }
            }

            private async Task QuitAsync(Forms.ContextMenu menu)
            {
                Stage = "DEFERRED_QUIT";
                var window = _window;
                Expect(window.TryAcquireReview("mcp"));
                Send("--sign");
                Expect(window._activations.Count == 1);
                QuitItem(menu).PerformClick();
                Expect(window._quitting && !window._closed && window._busy && window.IsVisible);
                Send("--browser");
                Expect(window._activations.Count == 1 && !window.TryAcquireReview("browser"));
                window.EndExternalReview();
                await UntilAsync(() => window._closed);
                Expect(!window._busy && !window.IsVisible && window._activations.Count == 0);
                Expect(window._activationPump?.IsEnabled == false);
                Send("--settings");
                Expect(!window.TryAcquireReview("browser") && !window.IsVisible && window._activations.Count == 0);
            }
        }
    }
}
