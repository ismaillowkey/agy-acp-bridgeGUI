using System;
using System.Threading;
using System.Windows;

namespace AgyAcpBridge
{
    /// <summary>
    /// Application entry point enforcing single-instance behavior and restoring the existing tray window.
    /// </summary>
    public partial class App : Application
    {
        private const string MutexName = @"Local\AgyAcpBridge_SingleInstance_Mutex";
        private const string ShowEventName = @"Local\AgyAcpBridge_ShowWindow_Event";

        private Mutex _instanceMutex;
        private EventWaitHandle _showEvent;
        private CancellationTokenSource _signalCts;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            bool createdNew;
            _instanceMutex = new Mutex(true, MutexName, out createdNew);

            if (!createdNew)
            {
                SignalExistingInstance();
                Shutdown();
                return;
            }

            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            _signalCts = new CancellationTokenSource();

            MainWindow mainWindow = new MainWindow();
            MainWindow = mainWindow;
            mainWindow.Show();

            StartShowSignalListener(mainWindow, _signalCts.Token);
        }

        private static void SignalExistingInstance()
        {
            try
            {
                using (EventWaitHandle existingEvent = EventWaitHandle.OpenExisting(ShowEventName))
                {
                    existingEvent.Set();
                }
            }
            catch
            {
                // Existing instance may still be initializing or shutting down
            }
        }

        private void StartShowSignalListener(MainWindow window, CancellationToken token)
        {
            Thread listenerThread = new Thread(() =>
            {
                WaitHandle[] handles = new WaitHandle[] { _showEvent, token.WaitHandle };
                while (!token.IsCancellationRequested)
                {
                    int signaled = WaitHandle.WaitAny(handles);
                    if (signaled == 0)
                    {
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            window.Show();
                            if (window.WindowState == WindowState.Minimized)
                            {
                                window.WindowState = WindowState.Normal;
                            }
                            window.Topmost = true;
                            window.Topmost = false;
                            window.Activate();
                        }));
                    }
                    else
                    {
                        break;
                    }
                }
            })
            {
                IsBackground = true
            };
            listenerThread.Start();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (_signalCts != null)
            {
                _signalCts.Cancel();
                _signalCts.Dispose();
                _signalCts = null;
            }

            if (_showEvent != null)
            {
                _showEvent.Dispose();
                _showEvent = null;
            }

            if (_instanceMutex != null)
            {
                try
                {
                    _instanceMutex.ReleaseMutex();
                }
                catch
                {
                    // Ignore if mutex was not owned
                }
                _instanceMutex.Dispose();
                _instanceMutex = null;
            }

            base.OnExit(e);
        }
    }
}
