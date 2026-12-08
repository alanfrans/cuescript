using System.Runtime.InteropServices;

namespace CueScript.App;

internal sealed partial class MainForm
{
    private const int WM_GETMINMAXINFO = 0x0024;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.UseDarkScrollbars(_lineList);
        Theme.UseDarkScrollbars(_logBox);
        WindowChrome.ApplyDwmTheme(Handle, Theme.Current.IsDark);
        WindowChrome.ApplyRegionFallback(this, (int)(12 * DeviceDpi / 96f));
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState == FormWindowState.Normal)
        {
            _normalBounds = Bounds;
        }

        WindowChrome.ApplyRegionFallback(this, (int)(12 * DeviceDpi / 96f));
        _titleBar?.Invalidate();
    }

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        if (WindowState == FormWindowState.Normal)
        {
            _normalBounds = Bounds;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WindowChrome.WM_NCHITTEST)
        {
            base.WndProc(ref m);
            var x = unchecked((short)(long)m.LParam);
            var y = unchecked((short)((long)m.LParam >> 16));
            var grip = (int)(6 * DeviceDpi / 96f);
            if (WindowChrome.ResizeHitTest(this, new Point(x, y), grip) is int hit)
            {
                m.Result = (IntPtr)hit;
            }

            return;
        }

        if (m.Msg == WM_GETMINMAXINFO)
        {
            base.WndProc(ref m);
            // Borderless windows maximize over the taskbar unless limited to the working area.
            var info = Marshal.PtrToStructure<MINMAXINFO>(m.LParam);
            var screen = Screen.FromHandle(Handle);
            var work = screen.WorkingArea;
            var bounds = screen.Bounds;
            info.ptMaxPosition.X = work.Left - bounds.Left;
            info.ptMaxPosition.Y = work.Top - bounds.Top;
            info.ptMaxSize.X = work.Width;
            info.ptMaxSize.Y = work.Height;
            Marshal.StructureToPtr(info, m.LParam, true);
            return;
        }

        base.WndProc(ref m);
    }

    private void ShowPage(NavPage page)
    {
        if (page == NavPage.Settings)
        {
            OpenSettings();
            _nav.Selected = _page;
            _lineList.Focus();
            return;
        }

        _page = page;
        _nav.Selected = page;
        _servicePage.Visible = page == NavPage.Service;
        _logPage.Visible = page == NavPage.Log;
        _bulletinView.Visible = page == NavPage.WebPage;
        if (page == NavPage.WebPage)
        {
            _bulletinView.SetUrl(_config.EffectiveWebPageUrl);
            _bulletinView.LoadPage(force: false);
            _bulletinView.BringToFront();
        }
        else if (page == NavPage.Log)
        {
            _logPage.BringToFront();
        }
        else
        {
            _servicePage.BringToFront();
            _lineList.Focus();
        }
    }

    private void ApplyThemeToMain()
    {
        var theme = Theme.Current;
        BackColor = theme.Background;
        _servicePage.BackColor = theme.Background;
        _logPage.BackColor = theme.Background;
        _lineList.BackColor = theme.Background;
        _logBox.BackColor = theme.Surface;
        _logBox.ForeColor = theme.Text;
        _titleLabel.ForeColor = theme.Text;
        _sourceLabel.ForeColor = theme.MutedText;
        _autoAdvanceBox.ForeColor = theme.Text;
        _delayBox.BackColor = theme.Input;
        _delayBox.ForeColor = theme.Text;
        _status.BackColor = theme.Background;
        _statusLabel.ForeColor = theme.MutedText;
        foreach (Control c in _servicePage.Controls)
        {
            TintContainers(c, theme);
        }

        _bulletinView.ApplyTheme();
        Theme.UseDarkScrollbars(_lineList);
        Theme.UseDarkScrollbars(_logBox);
        _titleBar.Invalidate();
        _nav.Invalidate();
        _lineList.Invalidate();
        if (IsHandleCreated)
        {
            WindowChrome.ApplyDwmTheme(Handle, theme.IsDark);
        }

        Invalidate(true);
    }

    private static void TintContainers(Control control, Theme theme)
    {
        if (control is Panel or TableLayoutPanel or FlowLayoutPanel)
        {
            control.BackColor = theme.Background;
        }

        if (control is Label label)
        {
            label.ForeColor = label.Tag as string == "muted" ? theme.MutedText : theme.Text;
        }

        if (control is NumericUpDown numeric)
        {
            numeric.BackColor = theme.Input;
            numeric.ForeColor = theme.Text;
        }

        foreach (Control child in control.Controls)
        {
            TintContainers(child, theme);
        }
    }

    private void RestoreWindowPlacement()
    {
        var placement = _config.Window;
        if (placement is null || placement.Width < MinimumSize.Width || placement.Height < MinimumSize.Height)
        {
            return;
        }

        var bounds = new Rectangle(placement.Left ?? Left, placement.Top ?? Top, placement.Width, placement.Height);
        var visible = Screen.AllScreens.Any(screen => screen.WorkingArea.IntersectsWith(bounds));
        if (visible && placement.Left is not null)
        {
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
        }
        else
        {
            Size = bounds.Size;
        }

        if (placement.Maximized)
        {
            WindowState = FormWindowState.Maximized;
        }
    }

    private void SaveWindowPlacement()
    {
        var bounds = WindowState == FormWindowState.Normal ? Bounds : _normalBounds;
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        _config.Window = new WindowPlacement
        {
            Width = bounds.Width,
            Height = bounds.Height,
            Left = bounds.Left,
            Top = bounds.Top,
            Maximized = WindowState == FormWindowState.Maximized
        };
        try
        {
            _config.SavePreferred(_applicationDirectory);
        }
        catch
        {
            // Remembering the window size is best-effort.
        }
    }
}

/// <summary>
/// Owner-drawn ListBox that paints every visible item into one off-screen buffer.
/// A plain ListBox ignores DoubleBuffered and erases each item before redrawing it,
/// which made the animated current card flicker on real Windows.
/// </summary>
internal sealed class BufferedListBox : ListBox
{
    private const int WmEraseBkgnd = 0x0014;

    public BufferedListBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmEraseBkgnd)
        {
            m.Result = (IntPtr)1;
            return;
        }

        base.WndProc(ref m);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using (var background = new SolidBrush(BackColor))
        {
            e.Graphics.FillRectangle(background, e.ClipRectangle);
        }

        if (DrawMode == DrawMode.Normal)
        {
            base.OnPaint(e);
            return;
        }

        for (var i = Math.Max(TopIndex, 0); i < Items.Count; i++)
        {
            var bounds = GetItemRectangle(i);
            if (bounds.Top > ClientSize.Height)
            {
                break;
            }

            if (!bounds.IntersectsWith(e.ClipRectangle))
            {
                continue;
            }

            var state = DrawItemState.None;
            if (GetSelected(i))
            {
                state |= DrawItemState.Selected;
            }

            if (Focused && i == SelectedIndex)
            {
                state |= DrawItemState.Focus;
            }

            OnDrawItem(new DrawItemEventArgs(e.Graphics, Font, bounds, i, state, ForeColor, BackColor));
        }
    }

    protected override void OnSelectedIndexChanged(EventArgs e)
    {
        base.OnSelectedIndexChanged(e);
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        Invalidate();
    }
}

internal sealed partial class MainForm
{
    private void RunNow()
    {
        var line = _session.RunNow(DateTime.UtcNow);
        _lineList.Invalidate();
        if (line is null)
        {
            SetStatus("Nothing selected. Click a line first.");
            return;
        }

        var option = line.SelectedOption;
        var hasSteps = option == LineOption.Alt ? line.HasAlt : line.HasAction;
        if (hasSteps)
        {
            SetStatus($"Run now ({option}): {line.Text}");
            _ = RunCommittedAsync(line, option);
        }
        else
        {
            SetStatus($"Run now ({option}): {line.Text} — no action");
        }
    }
}

internal sealed partial class MainForm
{
    private void LogSafe2(string message)
    {
        if (IsHandleCreated && !IsDisposed)
        {
            BeginInvoke(() => Log(message));
        }
    }

    private RecordingItem? CurrentRecordingItem()
    {
        if (InvokeRequired)
        {
            return (RecordingItem?)Invoke(CurrentRecordingItem);
        }

        var line = _session.CurrentLine;
        if (line is null)
        {
            return null;
        }

        return new RecordingItem(line.Text, line.SelectedOption.ToString(), line.Trigger?.Word ?? string.Empty, line.Index);
    }

    private async Task ConnectObsForEventsAsync()
    {
        try
        {
            await _obs.EnsureConnectedAsync();
            Log("Listening to OBS for recording start/stop.");
        }
        catch (Exception ex)
        {
            Log("Not connected to OBS yet (recording names need OBS): " + ex.Message);
        }
    }
}
