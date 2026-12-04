using System;
using System.Threading;
using System.Windows.Forms;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Presenters;
using WindowsFormsApp3.Utils;

namespace WindowsFormsApp3.Forms.Utils
{
    /// <summary>
    /// 在独立 STA 界面线程托管 PitStop 流水号悬浮助手，使其与主程序及材料选择框的模态消息循环完全隔离。
    /// </summary>
    internal sealed class PitStopFloatingHost : IDisposable
    {
        private readonly Action<PitStopSerialOptions> _saveOptions;
        private readonly Action _onVisibilityChanged;
        private readonly object _sync = new object();
        private Thread _uiThread;
        private PitStopSerialFloatingForm _form;
        private PitStopSerialPresenter _presenter;
        private volatile bool _isVisible;
        private volatile bool _disposed;
        private int _uiThreadId;

        public PitStopFloatingHost(Action<PitStopSerialOptions> saveOptions, Action onVisibilityChanged = null)
        {
            _saveOptions = saveOptions ?? throw new ArgumentNullException(nameof(saveOptions));
            _onVisibilityChanged = onVisibilityChanged;
        }

        public bool IsVisible => _isVisible;
        internal int UiThreadId => _uiThreadId;

        public void Show()
        {
            if (_disposed)
                return;

            EnsureStarted();
            InvokeOnUiThread(form =>
            {
                if (!form.Visible)
                    form.Show();
                form.EnsureTopMost();
            });
        }

        public void Hide()
        {
            if (_disposed)
                return;

            InvokeOnUiThread(form =>
            {
                if (form.Visible)
                    form.Hide();
            });
        }

        internal T QueryOnUiThread<T>(Func<PitStopSerialFloatingForm, T> selector)
        {
            PitStopSerialFloatingForm form;
            lock (_sync)
            {
                form = _form;
            }
            if (form == null || form.IsDisposed || !form.IsHandleCreated)
                return default;
            return (T)form.Invoke(new Func<T>(() => form.IsDisposed ? default : selector(form)));
        }

        private void EnsureStarted()
        {
            ManualResetEventSlim ready = null;
            lock (_sync)
            {
                if (_disposed || (_uiThread != null && _uiThread.IsAlive && _form != null && !_form.IsDisposed))
                    return;

                ready = new ManualResetEventSlim(false);
                _uiThread = new Thread(() => RunUiLoop(ready))
                {
                    Name = "PitStopSerialFloatingUI",
                    IsBackground = true
                };
                _uiThread.SetApartmentState(ApartmentState.STA);
                _uiThread.Start();
            }

            try
            {
                ready.Wait(TimeSpan.FromSeconds(5));
            }
            finally
            {
                ready.Dispose();
            }
        }

        private void RunUiLoop(ManualResetEventSlim ready)
        {
            _uiThreadId = Thread.CurrentThread.ManagedThreadId;
            PitStopSerialFloatingForm form = null;
            PitStopSerialPresenter presenter = null;
            try
            {
                form = new PitStopSerialFloatingForm();
                form.RestorePosition(AppSettings.PitStopSerialOptions);
                bool HasOwnModal() => form.IsHandleCreated && !PitStopFloatingNative.IsWindowEnabled(form.Handle);
                presenter = new PitStopSerialPresenter(form, _saveOptions, HasOwnModal);
                form.VisibleChanged += (_, _) =>
                {
                    _isVisible = form.Visible;
                    _onVisibilityChanged?.Invoke();
                };
                form.FormClosing += (_, e) =>
                {
                    if (!_disposed && e.CloseReason == CloseReason.UserClosing)
                    {
                        e.Cancel = true;
                        form.Hide();
                    }
                };

                // 先创建句柄并挂入启动信号，确保消息循环已开始运行后再放行主线程调用。
                var _ = form.Handle;
                lock (_sync)
                {
                    _form = form;
                    _presenter = presenter;
                }
                form.BeginInvoke(new Action(() => ready.Set()));
                form.Show();
                form.EnsureTopMost();
                Application.Run();
            }
            catch (Exception ex)
            {
                LogHelper.Error("PitStop 悬浮助手独立界面线程异常退出。", ex);
                try { ready.Set(); } catch (ObjectDisposedException) { }
            }
            finally
            {
                _isVisible = false;
                lock (_sync)
                {
                    if (ReferenceEquals(_form, form))
                    {
                        _form = null;
                        _presenter = null;
                    }
                }
                presenter?.Dispose();
                form?.Dispose();
            }
        }

        private void InvokeOnUiThread(Action<PitStopSerialFloatingForm> action)
        {
            PitStopSerialFloatingForm form;
            lock (_sync)
            {
                form = _form;
            }
            if (form == null || form.IsDisposed || !form.IsHandleCreated)
                return;

            try
            {
                form.BeginInvoke(new Action(() =>
                {
                    if (!form.IsDisposed && !form.Disposing)
                        action(form);
                }));
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;

            Thread thread;
            PitStopSerialFloatingForm form;
            lock (_sync)
            {
                thread = _uiThread;
                form = _form;
            }

            if (form != null && !form.IsDisposed && form.IsHandleCreated)
            {
                try
                {
                    form.BeginInvoke(new Action(() =>
                    {
                        if (!form.IsDisposed)
                            form.Close();
                        Application.ExitThread();
                    }));
                }
                catch (ObjectDisposedException) { }
                catch (InvalidOperationException) { }
            }

            if (thread != null && thread.IsAlive && thread.ManagedThreadId != Thread.CurrentThread.ManagedThreadId)
            {
                thread.Join(1000);
            }
        }
    }
}
