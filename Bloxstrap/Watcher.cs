using Bloxstrap.AppData;
using Bloxstrap.Integrations;

namespace Bloxstrap
{
    public class Watcher : IDisposable
    {
        private readonly InterProcessLock _lock = new("Watcher");

        private readonly WatcherData? _watcherData;
        
        public readonly NotifyIconWrapper? _notifyIcon;

        public static string? robloxPath;

        public static int? processId;

        public readonly ActivityWatcher? ActivityWatcher;

        public readonly DiscordRichPresence? RichPresence;

        public readonly WindowController? WindowController;

        public readonly DesktopController? DesktopController;

        public const string EXPOSED_DATA_DIR = "content\\bloxstrap";

        public Watcher()
        {
            const string LOG_IDENT = "Watcher";

            if (!_lock.IsAcquired)
            {
                App.Logger.WriteLine(LOG_IDENT, "Watcher instance already exists");
                return;
            }

            string? watcherDataArg = App.LaunchSettings.WatcherFlag.Data;

            if (string.IsNullOrEmpty(watcherDataArg))
            {
//#if DEBUG
                RobloxPlayerData playerData = new();
                string path = playerData.ExecutablePath;
                if (!File.Exists(path))
                    throw new ApplicationException("Roblox player is not been installed");

                using var gameClientProcess = Process.Start(path);
                _watcherData = new() { ProcessId = gameClientProcess.Id, RobloxDirectory = playerData.Directory};
//#else
                //throw new Exception("Watcher data not specified");
//#endif
            }
            else
            {
                _watcherData = JsonSerializer.Deserialize<WatcherData>(Encoding.UTF8.GetString(Convert.FromBase64String(watcherDataArg)));
            }

            if (_watcherData is null)
                throw new Exception("Watcher data is invalid");

            robloxPath = _watcherData.RobloxDirectory;
            processId = _watcherData.ProcessId;

            if (App.Settings.Prop.EnableActivityTracking)
            {
                if (robloxPath != null)
                {
                    var idsPath = Path.Combine(robloxPath, EXPOSED_DATA_DIR);

                    // make sure it exists
                    Directory.CreateDirectory(idsPath);

                    var directory = new DirectoryInfo(idsPath);

                    // clear
                    foreach (FileInfo file in directory.GetFiles()) file.Delete();
                    foreach (DirectoryInfo subDirectory in directory.GetDirectories()) subDirectory.Delete(true);

                    System.Drawing.Bitmap enabledBitmap = new System.Drawing.Bitmap(1, 1);
                    enabledBitmap.SetPixel(0, 0, System.Drawing.Color.White);
                    enabledBitmap.Save(Path.Combine(idsPath, $"enabled.png"), System.Drawing.Imaging.ImageFormat.Png);
                }

                ActivityWatcher = new(this, _watcherData.LogFile);

                if (App.Settings.Prop.UseDisableAppPatch)
                {
                    ActivityWatcher.OnAppClose += delegate
                    {
                        App.Logger.WriteLine(LOG_IDENT, "Received desktop app exit, closing Roblox");
                        using var process = Process.GetProcessById(_watcherData.ProcessId);
                        process.CloseMainWindow();
                    };
                }

                if (App.Settings.Prop.UseDiscordRichPresence)
                    RichPresence = new(ActivityWatcher);

                if (App.Settings.Prop.UseWindowControl) 
                    WindowController = new(ActivityWatcher);

                DesktopController = new(ActivityWatcher);
            }

            _notifyIcon = new(this);
        }

        public void KillRobloxProcess() => CloseProcess(_watcherData!.ProcessId, true);

        public void CloseProcess(int pid, bool force = false)
        {
            const string LOG_IDENT = "Watcher::CloseProcess";

            try
            {
                using var process = Process.GetProcessById(pid);

                App.Logger.WriteLine(LOG_IDENT, $"Killing process '{process.ProcessName}' (pid={pid}, force={force})");

                if (process.HasExited)
                {
                    App.Logger.WriteLine(LOG_IDENT, $"PID {pid} has already exited");
                    return;
                }

                if (force)
                    process.Kill();
                else
                    process.CloseMainWindow();
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine(LOG_IDENT, $"PID {pid} could not be closed");
                App.Logger.WriteException(LOG_IDENT, ex);
            }
        }

        public async Task Run()
        {
            if (!_lock.IsAcquired || _watcherData is null)
                return;

            ActivityWatcher?.Start();

            while (Utilities.GetProcessesSafe().Any(x => x.Id == _watcherData.ProcessId))
                await Task.Delay(1000);

            if (_watcherData.AutoclosePids is not null)
            {
                foreach (int pid in _watcherData.AutoclosePids)
                    CloseProcess(pid);
            }

            if (App.LaunchSettings.TestModeFlag.Active)
                Process.Start(Paths.Process, "-settings -testmode");
        }

        public void Dispose()
        {
            App.Logger.WriteLine("Watcher::Dispose", "Disposing Watcher");

            _notifyIcon?.Dispose();
            RichPresence?.Dispose();
            WindowController?.Dispose();
            DesktopController?.Dispose();

            if (robloxPath != null)
            {
                var idsPath = Path.Combine(robloxPath, EXPOSED_DATA_DIR);
                if (Directory.Exists(idsPath))
                    Directory.Delete(idsPath, true);
            }

            GC.SuppressFinalize(this);
        }
    }
}
