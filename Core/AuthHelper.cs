using AudioRecorderTrayApp.Services;

namespace AudioRecorderTrayApp.Core
{
    public static class AuthHelper
    {
        /// <summary>Asks the user to sign in again. Returns false if the window was closed instead.</summary>
        public static bool SignInAgain()
        {
            Logger.Warn("The sign-in has expired");
            return System.Windows.Application.Current.Dispatcher.Invoke(() => new LoginWindow().ShowDialog() == true);
        }
    }
}
