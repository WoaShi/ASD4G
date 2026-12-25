using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Application = System.Windows.Application;
using DrawingBitmap = System.Drawing.Bitmap;
using DrawingColor = System.Drawing.Color;
using DrawingPadding = System.Windows.Forms.Padding;
using DrawingPen = System.Drawing.Pen;
using DrawingRectangle = System.Drawing.Rectangle;
using DrawingSolidBrush = System.Drawing.SolidBrush;
using FormsContextMenuStrip = System.Windows.Forms.ContextMenuStrip;
using FormsNotifyIcon = System.Windows.Forms.NotifyIcon;
using FormsProfessionalColorTable = System.Windows.Forms.ProfessionalColorTable;
using FormsToolStripItemRenderEventArgs = System.Windows.Forms.ToolStripItemRenderEventArgs;
using FormsToolStripItemTextRenderEventArgs = System.Windows.Forms.ToolStripItemTextRenderEventArgs;
using FormsToolStripMenuItem = System.Windows.Forms.ToolStripMenuItem;
using FormsToolStripProfessionalRenderer = System.Windows.Forms.ToolStripProfessionalRenderer;
using FormsToolStripRenderEventArgs = System.Windows.Forms.ToolStripRenderEventArgs;
using FormsToolStripSeparator = System.Windows.Forms.ToolStripSeparator;
using FormsToolStripSeparatorRenderEventArgs = System.Windows.Forms.ToolStripSeparatorRenderEventArgs;
using ImageSource = System.Windows.Media.ImageSource;

namespace ASD4G.Services;

public sealed class TrayIconService : IDisposable
{
    private const string DarkIconResourcePath = "pack://application:,,,/Assets/app.ico";
    private const string LightIconResourcePath = "pack://application:,,,/Assets/app-light.png";
    private const string PersonalizeKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string SystemUsesLightThemeValueName = "SystemUsesLightTheme";

    private readonly LocalizationService _localizationService;
    private readonly FormsContextMenuStrip _contextMenu;
    private readonly FormsNotifyIcon _notifyIcon;
    private readonly FormsToolStripMenuItem _showMenuItem;
    private readonly FormsToolStripMenuItem _exitMenuItem;
    private readonly FormsToolStripSeparator _separatorItem;
    private readonly Icon _darkIcon;
    private readonly Icon _lightIcon;
    private readonly ImageSource _darkWindowIcon;
    private readonly ImageSource _lightWindowIcon;
    private bool _disposed;
    private bool _usingDarkIcon;

    public TrayIconService(LocalizationService localizationService)
    {
        _localizationService = localizationService;
        _darkIcon = LoadIconFromResource(DarkIconResourcePath);
        _lightIcon = LoadIconFromBitmapResource(LightIconResourcePath);
        _darkWindowIcon = CreateImageSource(_darkIcon);
        _lightWindowIcon = CreateImageSource(_lightIcon);

        _showMenuItem = new FormsToolStripMenuItem
        {
            Padding = new DrawingPadding(6, 4, 12, 4)
        };
        _showMenuItem.Click += (_, _) => ShowRequested?.Invoke(this, EventArgs.Empty);

        _exitMenuItem = new FormsToolStripMenuItem
        {
            Padding = new DrawingPadding(6, 4, 12, 4)
        };
        _exitMenuItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        _separatorItem = new FormsToolStripSeparator();

        _contextMenu = new FormsContextMenuStrip
        {
            ShowImageMargin = false,
            Padding = new DrawingPadding(4)
        };
        _contextMenu.Items.Add(_showMenuItem);
        _contextMenu.Items.Add(_separatorItem);
        _contextMenu.Items.Add(_exitMenuItem);

        _notifyIcon = new FormsNotifyIcon
        {
            ContextMenuStrip = _contextMenu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => ShowRequested?.Invoke(this, EventArgs.Empty);

        _localizationService.LanguageChanged += OnLanguageChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        UpdateLocalization();
        RefreshIconTheme();
    }

    public event EventHandler? ShowRequested;

    public event EventHandler? ExitRequested;

    public event EventHandler? IconThemeChanged;

    public ImageSource CurrentWindowIcon => _usingDarkIcon ? _darkWindowIcon : _lightWindowIcon;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _localizationService.LanguageChanged -= OnLanguageChanged;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _contextMenu.Dispose();
        _darkIcon.Dispose();
        _lightIcon.Dispose();
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        RunOnUiThread(UpdateLocalization);
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.Color or
            UserPreferenceCategory.General or
            UserPreferenceCategory.VisualStyle or
            UserPreferenceCategory.Window)
        {
            RunOnUiThread(RefreshIconTheme);
        }
    }

    private void UpdateLocalization()
    {
        _notifyIcon.Text = LimitToolTipText(_localizationService.Translate("App.Name"));
        _showMenuItem.Text = _localizationService.Translate("Tray.Show");
        _exitMenuItem.Text = _localizationService.Translate("Tray.Exit");
    }

    private void RefreshIconTheme()
    {
        var shouldUseDarkIcon = IsLightTaskbar();
        if (_notifyIcon.Icon is not null && _usingDarkIcon == shouldUseDarkIcon)
        {
            return;
        }

        _usingDarkIcon = shouldUseDarkIcon;
        _notifyIcon.Icon = _usingDarkIcon ? _darkIcon : _lightIcon;
        ApplyContextMenuTheme(isDarkTheme: !shouldUseDarkIcon);
        IconThemeChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ApplyContextMenuTheme(bool isDarkTheme)
    {
        var palette = isDarkTheme ? TrayMenuPalette.Dark : TrayMenuPalette.Light;
        _contextMenu.Renderer = new TrayMenuRenderer(palette);
        _contextMenu.BackColor = palette.Background;
        _contextMenu.ForeColor = palette.Text;
        _showMenuItem.ForeColor = palette.Text;
        _exitMenuItem.ForeColor = palette.Text;
        _contextMenu.Invalidate();
    }

    private static bool IsLightTaskbar()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKeyPath);
            var value = key?.GetValue(SystemUsesLightThemeValueName);
            return value is int themeValue ? themeValue != 0 : true;
        }
        catch
        {
            return true;
        }
    }

    private static Icon LoadIconFromResource(string resourcePath)
    {
        using var stream = OpenResourceStream(resourcePath);
        using var icon = new Icon(stream);
        return (Icon)icon.Clone();
    }

    private static Icon LoadIconFromBitmapResource(string resourcePath)
    {
        using var stream = OpenResourceStream(resourcePath);
        using var bitmap = new DrawingBitmap(stream);
        var handle = bitmap.GetHicon();

        try
        {
            using var icon = Icon.FromHandle(handle);
            return (Icon)icon.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    private static Stream OpenResourceStream(string resourcePath)
    {
        var resourceStream = Application.GetResourceStream(new Uri(resourcePath));
        if (resourceStream?.Stream is null)
        {
            throw new InvalidOperationException($"Unable to load resource '{resourcePath}'.");
        }

        return resourceStream.Stream;
    }

    private static ImageSource CreateImageSource(Icon icon)
    {
        var imageSource = Imaging.CreateBitmapSourceFromHIcon(
            icon.Handle,
            Int32Rect.Empty,
            BitmapSizeOptions.FromWidthAndHeight(32, 32));
        imageSource.Freeze();
        return imageSource;
    }

    private static string LimitToolTipText(string text)
    {
        return text.Length <= 63 ? text : text[..63];
    }

    private static void RunOnUiThread(Action action)
    {
        var dispatcher = Application.Current.Dispatcher;
        if (dispatcher.CheckAccess())
        {
            action();
            return;
        }

        dispatcher.BeginInvoke(action);
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);

    private sealed record TrayMenuPalette(
        DrawingColor Background,
        DrawingColor Border,
        DrawingColor Hover,
        DrawingColor Separator,
        DrawingColor Text)
    {
        public static TrayMenuPalette Light { get; } = new(
            Background: DrawingColor.FromArgb(249, 249, 249),
            Border: DrawingColor.FromArgb(224, 224, 224),
            Hover: DrawingColor.FromArgb(236, 236, 236),
            Separator: DrawingColor.FromArgb(229, 229, 229),
            Text: DrawingColor.FromArgb(26, 26, 26));

        public static TrayMenuPalette Dark { get; } = new(
            Background: DrawingColor.FromArgb(44, 44, 44),
            Border: DrawingColor.FromArgb(69, 69, 69),
            Hover: DrawingColor.FromArgb(62, 62, 62),
            Separator: DrawingColor.FromArgb(66, 66, 66),
            Text: DrawingColor.FromArgb(255, 255, 255));
    }

    private sealed class TrayMenuColorTable(TrayMenuPalette palette) : FormsProfessionalColorTable
    {
        public override DrawingColor ToolStripDropDownBackground => palette.Background;

        public override DrawingColor MenuBorder => palette.Border;

        public override DrawingColor MenuItemBorder => DrawingColor.Transparent;

        public override DrawingColor MenuItemSelected => palette.Hover;

        public override DrawingColor MenuItemSelectedGradientBegin => palette.Hover;

        public override DrawingColor MenuItemSelectedGradientEnd => palette.Hover;

        public override DrawingColor SeparatorDark => palette.Separator;

        public override DrawingColor SeparatorLight => palette.Separator;
    }

    private sealed class TrayMenuRenderer(TrayMenuPalette palette)
        : FormsToolStripProfessionalRenderer(new TrayMenuColorTable(palette))
    {
        protected override void OnRenderToolStripBorder(FormsToolStripRenderEventArgs e)
        {
            using var pen = new DrawingPen(palette.Border);
            var bounds = new DrawingRectangle(0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
            e.Graphics.DrawRectangle(pen, bounds);
        }

        protected override void OnRenderMenuItemBackground(FormsToolStripItemRenderEventArgs e)
        {
            var bounds = new DrawingRectangle(2, 1, e.Item.Width - 4, e.Item.Height - 2);
            using var brush = new DrawingSolidBrush(e.Item.Selected ? palette.Hover : palette.Background);
            e.Graphics.FillRectangle(brush, bounds);
        }

        protected override void OnRenderSeparator(FormsToolStripSeparatorRenderEventArgs e)
        {
            var y = e.Item.Height / 2;
            using var pen = new DrawingPen(palette.Separator);
            e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
        }

        protected override void OnRenderItemText(FormsToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = palette.Text;
            base.OnRenderItemText(e);
        }
    }
}
