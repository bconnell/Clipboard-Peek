using System;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ClipboardPeek.Core;

namespace ClipboardPeek;

public sealed class OverlayWindow : Window
{
    private readonly PreviewState _preview = new();
    private readonly ClipboardChangeGate _changeGate = new();
    private readonly DispatcherTimer _clipboardTimer;
    private readonly Border _surface;
    private readonly TextBox _textBox;
    private readonly TextBlock _opacityLabel;
    private readonly TextBlock _status;
    private readonly Button _freezeButton;
    private readonly Button _maskButton;
    private readonly Button _pinButton;

    private bool _readingClipboard;
    private long _readStartedTimestamp;
    private bool _openedOnce;
    private bool _closed;
    private IClipboard? _monitorClipboard;

    public OverlayWindow()
    {
        ulong? startupSequence = WindowsClipboardSequence.Read();
        if (startupSequence.HasValue)
        {
            _changeGate.PrimeSequence(startupSequence.Value);
        }

        Title = "Clipboard Peek";
        Width = 440;
        Height = 250;
        MinWidth = 400;
        MinHeight = 170;
        CanResize = true;
        Topmost = true;
        // The window is initially invisible; a tray menu makes the process recoverable.
        ShowInTaskbar = false;
        ShowActivated = false;
        Opacity = 0;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowDecorations = WindowDecorations.None;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;

        _opacityLabel = new TextBlock
        {
            Foreground = Brushes.White,
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center
        };

        _status = new TextBlock
        {
            Foreground = Brushes.LightGray,
            FontSize = 10,
            Text = "Local preview. No history saved.",
            VerticalAlignment = VerticalAlignment.Center
        };

        _textBox = new TextBox
        {
            Text = _preview.DisplayText,
            AcceptsReturn = true,
            IsReadOnly = true,
            // A projection of clipboard content must not keep an undo history.
            IsUndoEnabled = false,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 14,
            FontFamily = FontFamily.Default,
            Background = Brushes.Transparent,
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(4)
        };

        AutomationProperties.SetName(_textBox, "Clipboard text preview");

        _freezeButton = MakeButton("Freeze");
        _freezeButton.Click += (_, _) =>
        {
            _changeGate.InvalidatePendingRead();
            _preview.SetFrozen(!_preview.IsFrozen);
            RenderState();
        };

        _maskButton = MakeButton("Hide");
        _maskButton.Click += (_, _) =>
        {
            _preview.SetMasked(!_preview.IsMasked);
            RenderState();
        };

        _pinButton = MakeButton("Unpin");
        _pinButton.Click += (_, _) =>
        {
            Topmost = !Topmost;
            RenderState();
        };

        Button clearButton = MakeButton("Clear");
        clearButton.Click += (_, _) =>
        {
            _preview.Clear();
            RenderState();
            DismissPreview();
        };

        Button closeButton = MakeButton("×");
        AutomationProperties.SetName(closeButton, "Dismiss preview");
        ToolTip.SetTip(closeButton, "Dismiss preview. Clipboard Peek remains in the tray.");
        closeButton.Click += (_, _) => DismissPreview();

        Slider opacitySlider = new()
        {
            Minimum = 10,
            Maximum = 100,
            Value = 30,
            Width = 108,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0)
        };
        AutomationProperties.SetName(opacitySlider, "Background tint percent");
        opacitySlider.PropertyChanged += (_, eventArgs) =>
        {
            if (eventArgs.Property == RangeBase.ValueProperty)
            {
                ApplySurfaceOpacity(opacitySlider.Value);
            }
        };

        StackPanel titlePanel = new()
        {
            Orientation = Orientation.Horizontal,
            Spacing = 7,
            Children =
            {
                new TextBlock
                {
                    Text = "▣",
                    FontSize = 16,
                    Foreground = Brushes.LightSkyBlue,
                    VerticalAlignment = VerticalAlignment.Center
                },
                new TextBlock
                {
                    Text = "Clipboard Peek",
                    FontWeight = FontWeight.SemiBold,
                    FontSize = 13,
                    Foreground = Brushes.White,
                    VerticalAlignment = VerticalAlignment.Center
                }
            }
        };

        Border titleDragRegion = new()
        {
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            Focusable = true,
            Child = titlePanel,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        AutomationProperties.SetName(titleDragRegion, "Move or resize Clipboard Peek");
        AutomationProperties.SetHelpText(titleDragRegion, "Arrow keys move the window. Shift and arrow keys resize.");
        ToolTip.SetTip(titleDragRegion, "Focus title: arrows move, Shift + arrows resize.");
        titleDragRegion.GotFocus += (_, _) => titleDragRegion.BorderBrush = Brushes.LightSkyBlue;
        titleDragRegion.LostFocus += (_, _) => titleDragRegion.BorderBrush = Brushes.Transparent;
        titleDragRegion.KeyDown += (_, args) => HandleTitleKeyboard(args);
        titleDragRegion.PointerPressed += (_, eventArgs) =>
        {
            if (eventArgs.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                titleDragRegion.Focus();
                BeginMoveDrag(eventArgs);
            }
        };

        StackPanel headerActions = new()
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children = { _pinButton, _freezeButton, _maskButton, closeButton }
        };

        Grid header = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        header.Children.Add(titleDragRegion);
        Grid.SetColumn(headerActions, 1);
        header.Children.Add(headerActions);

        StackPanel rightFooter = new()
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                _opacityLabel,
                opacitySlider,
                clearButton
            }
        };

        Grid footer = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        footer.Children.Add(_status);
        Grid.SetColumn(rightFooter, 1);
        footer.Children.Add(rightFooter);

        Grid panelContents = new() { RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 8 };
        panelContents.Children.Add(header);
        Grid.SetRow(_textBox, 1);
        panelContents.Children.Add(_textBox);
        Grid.SetRow(footer, 2);
        panelContents.Children.Add(footer);

        _surface = new Border
        {
            Margin = new Thickness(3),
            Padding = new Thickness(10),
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(95, 122, 166, 226)),
            Child = panelContents
        };

        // The 3 by 3 overlay reserves 10 physical layout units for every edge and
        // corner. The surface is drawn underneath, with each resize zone on top.
        Grid resizeOverlay = new()
        {
            RowDefinitions = new RowDefinitions("10,*,10"),
            ColumnDefinitions = new ColumnDefinitions("10,*,10")
        };
        Grid.SetRowSpan(_surface, 3);
        Grid.SetColumnSpan(_surface, 3);
        resizeOverlay.Children.Add(_surface);
        AddResizeZone(resizeOverlay, 0, 0, WindowEdge.NorthWest, StandardCursorType.TopLeftCorner);
        AddResizeZone(resizeOverlay, 0, 1, WindowEdge.North, StandardCursorType.SizeNorthSouth);
        AddResizeZone(resizeOverlay, 0, 2, WindowEdge.NorthEast, StandardCursorType.TopRightCorner);
        AddResizeZone(resizeOverlay, 1, 0, WindowEdge.West, StandardCursorType.SizeWestEast);
        AddResizeZone(resizeOverlay, 1, 2, WindowEdge.East, StandardCursorType.SizeWestEast);
        AddResizeZone(resizeOverlay, 2, 0, WindowEdge.SouthWest, StandardCursorType.BottomLeftCorner);
        AddResizeZone(resizeOverlay, 2, 1, WindowEdge.South, StandardCursorType.SizeNorthSouth);
        AddResizeZone(resizeOverlay, 2, 2, WindowEdge.SouthEast, StandardCursorType.BottomRightCorner);
        Content = resizeOverlay;
        ApplySurfaceOpacity(opacitySlider.Value);
        RenderState();

        _clipboardTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(700)
        };
        _clipboardTimer.Tick += OnClipboardTick;
        Opened += (_, _) =>
        {
            if (_openedOnce)
            {
                return;
            }

            _openedOnce = true;
            // Create the native window without showing even a startup frame.
            _monitorClipboard = Clipboard;
            Hide();
            Opacity = 1;
            _clipboardTimer.Start();
            OnClipboardTick(this, EventArgs.Empty);
        };
        Closed += (_, _) =>
        {
            _closed = true;
            _clipboardTimer.Stop();
            _clipboardTimer.Tick -= OnClipboardTick;
            _monitorClipboard = null;
            _preview.DisposeContent();
            _textBox.Text = string.Empty;
            _changeGate.Reset();
        };
    }

    private void AddResizeZone(Grid root, int row, int column, WindowEdge edge, StandardCursorType cursor)
    {
        Border target = new()
        {
            Background = Brushes.Transparent,
            Cursor = new Cursor(cursor)
        };
        Grid.SetRow(target, row);
        Grid.SetColumn(target, column);
        target.PointerPressed += (_, args) =>
        {
            if (args.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                BeginResizeDrag(edge, args);
                args.Handled = true;
            }
        };
        root.Children.Add(target);
    }

    private void HandleTitleKeyboard(KeyEventArgs args)
    {
        if (args.KeyModifiers != KeyModifiers.None && args.KeyModifiers != KeyModifiers.Shift)
        {
            return;
        }

        (int x, int y) = args.Key switch
        {
            Key.Left => (-1, 0),
            Key.Right => (1, 0),
            Key.Up => (0, -1),
            Key.Down => (0, 1),
            _ => (0, 0)
        };
        if (x == 0 && y == 0)
        {
            return;
        }

        const double keyboardStep = 10; // A small DIP adjustment, not a window-size limit.
        try
        {
            if (args.KeyModifiers == KeyModifiers.Shift)
            {
                if (x != 0) Width = Math.Max(MinWidth, Bounds.Width + x * keyboardStep);
                if (y != 0) Height = Math.Max(MinHeight, Bounds.Height + y * keyboardStep);
            }
            else
            {
                int pixels = Math.Max(1, (int)Math.Round(keyboardStep * RenderScaling));
                PixelPoint proposed = new(Position.X + x * pixels, Position.Y + y * pixels);
                if (TitleIsReachable(proposed))
                {
                    Position = proposed;
                }
            }
        }
        catch (NotSupportedException)
        {
            _status.Text = "This desktop limits window positioning.";
        }

        args.Handled = true;
    }

    private bool TitleIsReachable(PixelPoint topLeft)
    {
        PixelPoint titleAnchor = new(topLeft.X + (int)Math.Round(24 * RenderScaling),
            topLeft.Y + (int)Math.Round(24 * RenderScaling));
        foreach (Avalonia.Platform.Screen screen in Screens.All)
        {
            if (screen.WorkingArea.Contains(titleAnchor))
            {
                return true;
            }
        }
        return false;
    }

    public void ShowPreview(bool activate = false)
    {
        if (_closed)
        {
            return;
        }

        ShowInTaskbar = true;
        bool reopening = !IsVisible;
        if (reopening)
        {
            Show();
        }

        // Recover an unreachable title only when reopening or explicitly
        // requesting Show, never during ordinary clipboard-driven updates.
        if (reopening || activate)
        {
            try
            {
                if (!TitleIsReachable(Position) && Screens.Primary is Avalonia.Platform.Screen primary)
                {
                    Position = primary.WorkingArea.Position;
                }
            }
            catch (NotSupportedException)
            {
                // Some compositors do not expose absolute positioning.
                // Clipboard preview still works without this optional recovery.
            }
        }

        if (activate)
        {
            Activate();
        }
    }

    private void DismissPreview()
    {
        if (!_closed)
        {
            // Suppress the clipboard state present at the user's dismissal.
            // Windows can capture its native identity immediately. Elsewhere
            // only the most recently observed content can be identified.
            ulong? currentSequence = WindowsClipboardSequence.Read();
            if (currentSequence.HasValue)
            {
                _changeGate.PrimeSequence(currentSequence.Value);
            }
            else
            {
                _changeGate.InvalidatePendingRead();
            }
            Hide();
            ShowInTaskbar = false;
        }
    }

    private static Button MakeButton(string label) => new()
    {
        Content = label,
        FontSize = 11,
        MinWidth = 28,
        Padding = new Thickness(7, 3),
        Background = new SolidColorBrush(Color.FromArgb(65, 77, 112, 160)),
        Foreground = Brushes.White,
        VerticalAlignment = VerticalAlignment.Center
    };

    private void ApplySurfaceOpacity(double percent)
    {
        byte alpha = (byte)Math.Round(Math.Clamp(percent, 10, 100) * 255 / 100);
        _surface.Background = new SolidColorBrush(Color.FromArgb(alpha, 11, 21, 36));
        _opacityLabel.Text = $"Tint {Math.Round(percent):0}%";
    }

    private void RenderState()
    {
        _textBox.Text = _preview.DisplayText;
        _freezeButton.Content = _preview.IsFrozen ? "Resume" : "Freeze";
        _maskButton.Content = _preview.IsMasked ? "Show" : "Hide";
        _pinButton.Content = Topmost ? "Unpin" : "Pin";
    }

    private async void OnClipboardTick(object? sender, EventArgs eventArgs)
    {
        if (_closed || _preview.IsFrozen)
        {
            return;
        }

        if (_readingClipboard)
        {
            // A stalled platform clipboard owner may not accept cancellation.
            // Keep at most one read in flight and report the wait rather than
            // creating overlapping, potentially unbounded retrieval tasks.
            if (Stopwatch.GetElapsedTime(_readStartedTimestamp) >
                TimeSpan.FromTicks(_clipboardTimer.Interval.Ticks * 4))
            {
                _status.Text = "Waiting for clipboard.";
            }
            return;
        }

        _readingClipboard = true;
        _readStartedTimestamp = Stopwatch.GetTimestamp();
        try
        {
            bool available = await ReadClipboardAsync();
            if (!_closed)
            {
                _status.Text = available ? "Local preview. No history saved." : "Clipboard currently unavailable.";
            }
        }
        catch (Exception)
        {
            // Do not log clipboard data, including exceptions with private content.
            if (!_closed)
            {
                _status.Text = "Clipboard currently unavailable.";
            }
        }
        finally
        {
            _readingClipboard = false;
        }
    }

    private async Task<bool> ReadClipboardAsync()
    {
        IClipboard? clipboard = _monitorClipboard ?? Clipboard;
        if (clipboard is null)
        {
            return false;
        }

        ulong revision = _changeGate.ReadRevision;
        ulong? sequenceBefore = WindowsClipboardSequence.Read();
        if (_changeGate.HasUnchangedNativeSequence(sequenceBefore))
        {
            // On Windows an unchanged clipboard token avoids fetching large content.
            return true;
        }

        string? copiedText = await clipboard.TryGetTextAsync();
        ulong? sequenceAfter = WindowsClipboardSequence.Read();
        if (_closed || _preview.IsFrozen)
        {
            return true;
        }

        // Do not take a baseline from a clipboard that changed during the read.
        if (sequenceBefore.HasValue && sequenceAfter.HasValue &&
            sequenceBefore.Value != sequenceAfter.Value)
        {
            return true;
        }

        if (_changeGate.ObserveIfCurrent(copiedText, sequenceAfter, revision))
        {
            _preview.Observe(copiedText, force: true);
            RenderState();
            ShowPreview();
        }

        return true;
    }
}

internal static partial class WindowsClipboardSequence
{
    [LibraryImport("user32.dll", EntryPoint = "GetClipboardSequenceNumber")]
    private static partial uint GetClipboardSequenceNumber();

    internal static ulong? Read()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        uint sequence = GetClipboardSequenceNumber();
        return sequence == 0 ? null : sequence;
    }
}
