using System;
using System.Configuration;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Supabase;
using Supabase.Gotrue;

namespace AudioRecorderTrayApp
{
    public partial class App : System.Windows.Application
    {
        [STAThread]
        public static void Main(string[] args)
        {
            Velopack.VelopackApp.Build().Run();
            var app = new App();
            app.InitializeComponent();
            app.Run();
        }

        public static Supabase.Client Supabase { get; private set; } = null !;

        private static string SignInPath => Services.PrivateFile.PathOf("", "session");
        private static bool _isShowingFatalError = false;
        protected override async void OnStartup(StartupEventArgs e)
        {
            RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.Default;
            base.OnStartup(e);
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            AppDomain.CurrentDomain.UnhandledException += (s, args) => ShowFatalError(args.ExceptionObject as Exception, "AppDomain");
            DispatcherUnhandledException += (s, args) =>
            {
                args.Handled = true;
                if (MainWindow is { IsLoaded: true })
                    ReportError(args.Exception);
                else
                    ShowFatalError(args.Exception, "Dispatcher");
            };
            Exit += OnAppExit;
            Services.OldFiles.Encrypt();
            AppSettings.Load();
            var themeName = AppSettings.Current.Theme;
            var theme = themeName switch
            {
                "Темная" => Theme.Dark,
                "Системная" => Theme.System,
                _ => Theme.Light
            };
            ThemeManager.ApplyTheme(theme);
            await Services.DatabaseService.InitializeAsync();
            try
            {
                var url = Environment.GetEnvironmentVariable("SUPABASE_URL") ?? throw new InvalidOperationException("Set SUPABASE_URL before starting the application.");
                var key = Environment.GetEnvironmentVariable("SUPABASE_ANON_KEY") ?? throw new InvalidOperationException("Set SUPABASE_ANON_KEY before starting the application.");
                Supabase = new Supabase.Client(url, key, new Supabase.SupabaseOptions { AutoRefreshToken = true });
                SupabaseBaseUrl = url;
                await LoadSession();
                if (Supabase.Auth.CurrentUser == null)
                {
                    var loginWindow = new LoginWindow();
                    if (loginWindow.ShowDialog() != true)
                    {
                        this.Shutdown();
                        return;
                    }

                }

                var mainWindow = new MainWindow();
                MainWindow = mainWindow;
                var updateWindow = new UpdateWindow(mainWindow);
                updateWindow.Show();
            }
            catch (Exception ex)
            {
                ShowFatalError(ex, "OnStartup");
            }
        }

        public static string SupabaseBaseUrl { get; private set; } = string.Empty;

        private void OnAppExit(object sender, ExitEventArgs e)
        {
        }

        public static void SaveSession(Session session) => Services.PrivateFile.Write(SignInPath, JsonSerializer.Serialize(session));

        private static async Task LoadSession()
        {
            try
            {
                if (Services.PrivateFile.Read(SignInPath) is { } json
                    && JsonSerializer.Deserialize<Session>(json) is { AccessToken.Length: > 0, RefreshToken.Length: > 0 } session)
                    await Supabase.Auth.SetSession(session.AccessToken, session.RefreshToken);
            }
            catch (Exception ex)
            {
                // The user signs in again.
                Services.Logger.Warn($"The saved sign-in was not accepted: {ex.Message}");
            }
        }

        /// <summary>An error in one window must not close the program, because it may be recording.</summary>
        private static void ReportError(Exception ex)
        {
            Services.Logger.Error($"Unexpected error: {ex}");
            new NotificationWindow($"Ошибка: {ex.Message}. Подробности в журнале.").Show();
        }

        private void ShowFatalError(Exception? ex, string context)
        {
            if (_isShowingFatalError)
            {
                Debug.WriteLine("Предотвращена рекурсия в ShowFatalError");
                Environment.Exit(-1);
                return;
            }

            _isShowingFatalError = true;
            try
            {
                var errorMessage = $"Критическая ошибка ({context}):\n\n{ex?.ToString() ?? "Неизвестная ошибка."}";
                Services.Logger.Error(errorMessage);
                try
                {
                    System.Windows.MessageBox.Show(errorMessage, "Критическая ошибка приложения", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                catch
                {
                    Console.WriteLine($"FATAL ERROR: {errorMessage}");
                }
            }
            finally
            {
                this.Shutdown();
            }
        }
    }
}
