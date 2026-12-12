using System.Runtime.InteropServices;
using Message = Bloxstrap.Models.BloxstrapRPC.Message;

namespace Bloxstrap.Integrations
{
    public class DesktopController : IDisposable
    {
        private readonly ActivityWatcher _activityWatcher; // activity watcher
        private bool _changedWallpaper = false;
        private bool? userHasDesktopIconsVisible = null; // Does the user has the desktop icons visible? (WINDOWS SETTING)
        private List<string> filesToClear = new();

        private const int SW_HIDE = 0;
        private const int SW_SHOW = 5;
        private const int SW_SHOWNA = 8;

        private ulong _lastWallpaperSet = 0;

        public DesktopController(ActivityWatcher activityWatcher)
        {
            _activityWatcher = activityWatcher;
            _activityWatcher.OnSDKMessage += (_, message) => OnMessage(message);
            _activityWatcher.OnGameLeave += (_, _) => {
                resetDesktop();
                clearFileCache();
            };
        }

        public void clearFileCache()
        {
            foreach (string filePath in filesToClear)
                if (File.Exists(filePath))
                    File.Delete(filePath);

            filesToClear.Clear();
        }

        public void resetDesktop()
        {
            ResetDesktopVisibility();
            ResetWallpaper();
        }

        public void OnMessage(Message message)
        {
            const string LOG_IDENT = "DesktopController::OnMessage";
            if (!_activityWatcher.isUniverseAllowed) { return; }

            switch (message.Command)
            {
                case "CacheWallpaper":
                    {
                        if (!App.Settings.Prop.WallpaperControlEnabled) { break; }

                        ulong? wpAssetId = Deserialize<ulong>(message);

                        if (wpAssetId == null || wpAssetId <= 0)
                        {
                            App.Logger.WriteLine(LOG_IDENT, "Wallpaper asset id is null or not a valid number");
                            return;
                        } 

                        try
                        {
                            RobloxAPI.getImage((ulong)wpAssetId).ContinueWith((task) =>
                                {
                                    if (task.IsCompletedSuccessfully)
                                    {
                                        if (!filesToClear.Contains(task.Result))
                                            filesToClear.Add(task.Result);
                                    }
                                    else
                                    {
                                        App.Logger.WriteLine(LOG_IDENT, $"Failed to get asset for wallpaper: {task.Exception?.Message}");
                                    }
                                });;
                        } catch (Exception) { }
                        break;
                    }
                case "SetWallpaper":
                    {
                        if (!App.Settings.Prop.WallpaperControlEnabled) { break; }

                        WallpaperMessage? wallpaperData = Deserialize<WallpaperMessage>(message);

                        if (wallpaperData is null)
                        {
                            App.Logger.WriteLine(LOG_IDENT, "WallpaperData returned null or is not a valid format");
                            return;
                        }

                        if (wallpaperData.AssetId == null || wallpaperData.AssetId <= 0 || wallpaperData.Reset == true) // ik it's unsigned but like let me alone bro
                        {
                            ResetWallpaper();
                            return;
                        }

                        _changedWallpaper = true;
                        _lastWallpaperSet = (ulong)wallpaperData.AssetId;

                        App.Logger.WriteLine(LOG_IDENT, $"Changing wallpaper to {wallpaperData.AssetId}");

                        try
                        {
                            RobloxAPI.getImage(_lastWallpaperSet).ContinueWith((task) =>
                            {
                                if (task.IsCompletedSuccessfully)
                                {
                                    if (!filesToClear.Contains(task.Result))
                                        filesToClear.Add(task.Result);

                                    // cehck if we didn't take too long
                                    if (_changedWallpaper && _lastWallpaperSet == (ulong)wallpaperData.AssetId)
                                        WallpaperController.SetWallpaper(task.Result, wallpaperData.Style);
                                }
                                else
                                {
                                    App.Logger.WriteLine(LOG_IDENT, $"Failed to get asset for wallpaper: {task.Exception?.Message}");
                                }
                            });
                        } catch (Exception e)
                        {
                            App.Logger.WriteLine(LOG_IDENT, $"Failed to set wallpaper: {e.Message}");
                        }
                        break;
                    }
                case "SetDesktopVisibility":
                    {
                        if (!App.Settings.Prop.DesktopControlEnabled) { break; }
                        DesktopVisibilityMessage? desktopData = Deserialize<DesktopVisibilityMessage>(message);

                        if (desktopData is null)
                        {
                            App.Logger.WriteLine(LOG_IDENT, "Failed to parse message! (JSON deserialization returned null)");
                            return;
                        }

                        if (desktopData.Taskbar != null)
                            SetTaskbarVisibility(desktopData.Taskbar.Value);

                        if (desktopData.DesktopIcons != null)
                            SetDesktopIconsVisibility(desktopData.DesktopIcons.Value);

                        break;
                    }
                case "SendNotification":
                    {
                        DesktopNotification? notifData = Deserialize<DesktopNotification>(message);

                        if (notifData is null)
                        {
                            App.Logger.WriteLine(LOG_IDENT, "Failed to parse message! (JSON deserialization returned null)");
                            return;
                        }

                        _activityWatcher.watcher._notifyIcon?.ShowAlert(
                            notifData.Title ?? "",
                            notifData.Caption ?? "",
                            notifData.Duration ?? 5,
                            null);
                        break;
                    }
            }
        }

        private void SetTaskbarVisibility(bool visible)
        {
            IntPtr taskbar = FindWindow("Shell_TrayWnd", null);

            if (taskbar != IntPtr.Zero)
                ShowWindow(taskbar, visible ? SW_SHOW : SW_HIDE);

            IntPtr secondary = IntPtr.Zero;

            while ((secondary = FindWindowEx(IntPtr.Zero, secondary, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
            {
                ShowWindow(secondary, visible ? SW_SHOW : SW_HIDE);
            }
        }

        private void SetDesktopIconsVisibility(bool visible)
        {
            // If the user has the icons already disabled, ignore
            if (userHasDesktopIconsVisible == false) { return; }

            IntPtr desktopWnd;

            IntPtr progman = FindWindow("Progman", null);
            desktopWnd = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);

            if (desktopWnd == IntPtr.Zero)
            {
                IntPtr workerw = IntPtr.Zero;

                do
                {
                    workerw = FindWindowEx(IntPtr.Zero, workerw, "WorkerW", null);
                    desktopWnd = FindWindowEx(workerw, IntPtr.Zero, "SHELLDLL_DefView", null);
                }
                while (workerw != IntPtr.Zero && desktopWnd == IntPtr.Zero);
            }

            if (desktopWnd != IntPtr.Zero)
            {
                // icon stuff
                IntPtr listView = FindWindowEx(desktopWnd, IntPtr.Zero, "SysListView32", "FolderView");

                if (listView != IntPtr.Zero)
                {
                    if (userHasDesktopIconsVisible == null)
                        userHasDesktopIconsVisible = IsWindowVisible(listView);

                    if (userHasDesktopIconsVisible == true)
                    {
                        ShowWindow(listView, visible ? SW_SHOWNA : SW_HIDE);
                    }
                }
                    
            }
        }

        private void ResetDesktopVisibility()
        {
            SetTaskbarVisibility(true);
            SetDesktopIconsVisibility(true);
        }

        private void ResetWallpaper()
        {
            if (_changedWallpaper)
            {
                WallpaperController.ResetWallpaper();
                _changedWallpaper = false;
            }
        }
        public void Dispose()
        {
            resetDesktop();
            clearFileCache();

            GC.SuppressFinalize(this);
        }

        private static T? Deserialize<T>(Message message)
        {
            try
            {
                return message.Data.Deserialize<T>();
            }
            catch
            {
                return default;
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr FindWindowEx(
            IntPtr parentHandle,
            IntPtr childAfter,
            string className,
            string? windowTitle
        );

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
    }
}