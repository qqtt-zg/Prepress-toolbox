using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
            try
            {
                return (T)form.Invoke(new Func<T>(() => form.IsDisposed ? default : selector(form)));
            }
            catch (ObjectDisposedException) { return default; }
            catch (InvalidOperationException) { return default; }
        }

        private void EnsureStarted()
        {
            TaskCompletionSource<bool> ready = null;
            lock (_sync)
            {
                if (_disposed || (_uiThread != null && _uiThread.IsAlive && _form != null && !_form.IsDisposed))
                    return;

                ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _uiThread = new Thread(() => RunUiLoop(ready))
                {
                    Name = "PitStopSerialFloatingUI",
                    IsBackground = true
                };
                _uiThread.SetApartmentState(ApartmentState.STA);
                _uiThread.Start();
            }

            ready.Task.Wait(TimeSpan.FromSeconds(5));
        }

        private void RunUiLoop(TaskCompletionSource<bool> ready)
        {
            _uiThreadId = Thread.CurrentThread.ManagedThreadId;
            PitStopSerialFloatingForm form = null;
            PitStopSerialPresenter presenter = null;
            try
            {
                if (_disposed)
                {
                    ready.TrySetResult(false);
                    return;
                }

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
                form.FormClosed += (_, _) => Application.ExitThread();

                // 先创建句柄并挂入启动信号，确保消息循环已开始运行后再放行主线程调用。
                var _ = form.Handle;
                lock (_sync)
                {
                    if (_disposed)
                    {
                        ready.TrySetResult(false);
                        return;
                    }
                    _form = form;
                    _presenter = presenter;
                }
                form.BeginInvoke(new Action(() => ready.TrySetResult(true)));
                form.Show();
                form.EnsureTopMost();
                Application.Run();
            }
            catch (Exception ex)
            {
                LogHelper.Error("PitStop 悬浮助手独立界面线程异常退出。", ex);
                ready.TrySetResult(false);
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
                        // 先关闭本线程上正在显示的模态弹窗/子弹窗，避免阻塞消息循环退出。
                        foreach (var owned in form.OwnedForms.ToArray())
                        {
                            try
                            {
                                if (!owned.IsDisposed)
                                    owned.Close();
                            }
                            catch { }
                        }
                        foreach (var open in Application.OpenForms.OfType<Form>().ToArray())
                        {
                            if (ReferenceEquals(open, form) || open.IsDisposed || open.InvokeRequired)
                                continue;
                            try { open.Close(); }
                            catch { }
                        }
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
