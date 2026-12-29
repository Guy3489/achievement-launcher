using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace AchievementLauncher
{
    internal static class MessageBox
    {
        public static MessageBoxResult Show(string messageBoxText)
            => ShowCore(null, messageBoxText, string.Empty, MessageBoxButton.OK, MessageBoxImage.None, MessageBoxResult.OK);

        public static MessageBoxResult Show(string messageBoxText, string caption)
            => ShowCore(null, messageBoxText, caption, MessageBoxButton.OK, MessageBoxImage.None, MessageBoxResult.OK);

        public static MessageBoxResult Show(string messageBoxText, string caption, MessageBoxButton button)
            => ShowCore(null, messageBoxText, caption, button, MessageBoxImage.None, MessageBoxResult.None);

        public static MessageBoxResult Show(string messageBoxText, string caption, MessageBoxButton button, MessageBoxImage icon)
            => ShowCore(null, messageBoxText, caption, button, icon, MessageBoxResult.None);

        public static MessageBoxResult Show(string messageBoxText, string caption, MessageBoxButton button, MessageBoxImage icon, MessageBoxResult defaultResult)
            => ShowCore(null, messageBoxText, caption, button, icon, defaultResult);

        public static MessageBoxResult Show(string messageBoxText, string caption, MessageBoxButton button, MessageBoxImage icon, MessageBoxResult defaultResult, MessageBoxOptions options)
            => ShowCore(null, messageBoxText, caption, button, icon, defaultResult);

        public static MessageBoxResult Show(Window? owner, string messageBoxText)
            => ShowCore(owner, messageBoxText, string.Empty, MessageBoxButton.OK, MessageBoxImage.None, MessageBoxResult.OK);

        public static MessageBoxResult Show(Window? owner, string messageBoxText, string caption)
            => ShowCore(owner, messageBoxText, caption, MessageBoxButton.OK, MessageBoxImage.None, MessageBoxResult.OK);

        public static MessageBoxResult Show(Window? owner, string messageBoxText, string caption, MessageBoxButton button)
            => ShowCore(owner, messageBoxText, caption, button, MessageBoxImage.None, MessageBoxResult.None);

        public static MessageBoxResult Show(Window? owner, string messageBoxText, string caption, MessageBoxButton button, MessageBoxImage icon)
            => ShowCore(owner, messageBoxText, caption, button, icon, MessageBoxResult.None);

        public static MessageBoxResult Show(Window? owner, string messageBoxText, string caption, MessageBoxButton button, MessageBoxImage icon, MessageBoxResult defaultResult)
            => ShowCore(owner, messageBoxText, caption, button, icon, defaultResult);

        public static MessageBoxResult Show(Window? owner, string messageBoxText, string caption, MessageBoxButton button, MessageBoxImage icon, MessageBoxResult defaultResult, MessageBoxOptions options)
            => ShowCore(owner, messageBoxText, caption, button, icon, defaultResult);

        private static MessageBoxResult ShowCore(
            Window? owner,
            string? messageBoxText,
            string? caption,
            MessageBoxButton button,
            MessageBoxImage icon,
            MessageBoxResult defaultResult)
        {
            var app = System.Windows.Application.Current;
            if (app == null)
                return System.Windows.MessageBox.Show(messageBoxText ?? string.Empty, caption ?? string.Empty, button, icon, defaultResult);

            if (!app.Dispatcher.CheckAccess())
                return app.Dispatcher.Invoke(() => ShowCore(owner, messageBoxText, caption, button, icon, defaultResult));

            Window? targetOwner = owner ?? app.MainWindow;
            bool hasLiveOwner = targetOwner != null && targetOwner.IsLoaded && targetOwner.IsVisible;

            bool reducedMotion = false;
            if (targetOwner?.FindName("ChkReducedMotion") is CheckBox rmChk && rmChk.IsChecked == true)
                reducedMotion = true;

            var dialog = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                SizeToContent = SizeToContent.Height,
                Width = 522,
                WindowStartupLocation = hasLiveOwner ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                FontFamily = targetOwner?.FontFamily ?? new FontFamily("Segoe UI")
            };

            if (hasLiveOwner)
                dialog.Owner = targetOwner;

            if (targetOwner != null)
                dialog.Resources.MergedDictionaries.Add(targetOwner.Resources);

            string text = messageBoxText ?? string.Empty;
            string title = !string.IsNullOrWhiteSpace(caption) ? caption : GetDefaultTitle(icon);
            var (glyph, badgeBg, badgeBorder, glyphFg) = GetIconVisuals(targetOwner, icon);

            MessageBoxResult closeResult = button switch
            {
                MessageBoxButton.OK => MessageBoxResult.OK,
                MessageBoxButton.YesNo => MessageBoxResult.No,
                _ => MessageBoxResult.Cancel
            };
            MessageBoxResult result = closeResult;

            // Карточка (повторяет UpdateOverlay)
            var scale = new ScaleTransform(reducedMotion ? 1.0 : 0.95, reducedMotion ? 1.0 : 0.95);
            var card = new Border
            {
                Width = 470,
                MaxHeight = 560,
                Margin = new Thickness(26),
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(22),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = scale,
                Opacity = reducedMotion ? 1.0 : 0.0,
                Effect = new DropShadowEffect
                {
                    BlurRadius = 26,
                    ShadowDepth = 8,
                    Opacity = 0.35,
                    Color = Colors.Black
                }
            };
            card.SetResourceReference(Border.BackgroundProperty, "BgPanel");
            card.SetResourceReference(Border.BorderBrushProperty, "BorderControl");

            var layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            card.Child = layout;

            // Шапка
            var header = new Grid { Margin = new Thickness(0, 0, 0, 14), Background = Brushes.Transparent };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is not Button)
                {
                    try { dialog.DragMove(); } catch { }
                }
            };

            var iconBadge = new Border
            {
                Width = 40,
                Height = 40,
                CornerRadius = new CornerRadius(10),
                Background = badgeBg,
                BorderBrush = badgeBorder,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = glyph,
                    FontFamily = new FontFamily("Segoe MDL2 Assets"),
                    FontSize = 17,
                    Foreground = glyphFg,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetColumn(iconBadge, 0);
            header.Children.Add(iconBadge);

            var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            var titleText = new TextBlock
            {
                Text = title,
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            };
            titleText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");

            var subtitleText = new TextBlock
            {
                Text = "Achievement Launcher",
                FontSize = 11.5,
                Margin = new Thickness(0, 2, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            subtitleText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");

            titleStack.Children.Add(titleText);
            titleStack.Children.Add(subtitleText);
            Grid.SetColumn(titleStack, 1);
            header.Children.Add(titleStack);

            var closeBtn = new Button
            {
                Content = "✕",
                ToolTip = (UiLanguage.UseCatalog ? UiLanguage.Text("Close") : "Закрыть"),
                VerticalAlignment = VerticalAlignment.Top
            };
            if (dialog.TryFindResource("CloseIconButton") is Style closeStyle)
                closeBtn.Style = closeStyle;
            closeBtn.Click += (_, _) =>
            {
                result = closeResult;
                dialog.Close();
            };
            Grid.SetColumn(closeBtn, 2);
            header.Children.Add(closeBtn);

            Grid.SetRow(header, 0);
            layout.Children.Add(header);

            // Текст сообщения внутри скруглённого контейнера
            var bodyCard = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(0, 0, 0, 14)
            };
            bodyCard.SetResourceReference(Border.BackgroundProperty, "BgAchItem");
            bodyCard.SetResourceReference(Border.BorderBrushProperty, "BorderSubtle");

            var msgText = new TextBlock
            {
                Text = text,
                FontSize = 12.5,
                LineHeight = 18,
                TextWrapping = TextWrapping.Wrap
            };
            msgText.SetResourceReference(TextBlock.ForegroundProperty, "TextDescription");

            bodyCard.Child = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                MaxHeight = 260,
                Padding = new Thickness(0, 0, 4, 0),
                Content = msgText
            };

            Grid.SetRow(bodyCard, 1);
            layout.Children.Add(bodyCard);

            // Кнопки (как в UpdateOverlay)
            var btnGrid = BuildButtons(dialog, button, defaultResult, text, r =>
            {
                result = r;
                dialog.Close();
            });
            Grid.SetRow(btnGrid, 2);
            layout.Children.Add(btnGrid);

            dialog.Content = card;

            dialog.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    result = closeResult;
                    dialog.Close();
                    e.Handled = true;
                }
            };

            dialog.Loaded += (_, _) =>
            {
                if (reducedMotion) return;

                var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };
                card.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = easeOut });

                var pop = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.25 };
                var scaleAnim = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = pop };
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
            };

            // Затемнение родительского окна (как у UpdateOverlay)
            Grid? ownerRootGrid = hasLiveOwner ? targetOwner?.Content as Grid : null;
            Border? dimLayer = null;
            if (ownerRootGrid != null)
            {
                dimLayer = new Border
                {
                    Background = ResolveBrush(targetOwner, "BgOverlay", Color.FromArgb(0x99, 0, 0, 0)),
                    IsHitTestVisible = true,
                    Opacity = reducedMotion ? 1.0 : 0.0
                };
                Grid.SetColumnSpan(dimLayer, Math.Max(1, ownerRootGrid.ColumnDefinitions.Count));
                Grid.SetRowSpan(dimLayer, Math.Max(1, ownerRootGrid.RowDefinitions.Count));
                Panel.SetZIndex(dimLayer, 98);
                ownerRootGrid.Children.Add(dimLayer);

                if (!reducedMotion)
                {
                    dimLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    });
                }
            }

            try
            {
                dialog.ShowDialog();
            }
            finally
            {
                if (ownerRootGrid != null && dimLayer != null)
                    ownerRootGrid.Children.Remove(dimLayer);

                dialog.Content = null;
                if (targetOwner != null)
                    dialog.Resources.MergedDictionaries.Remove(targetOwner.Resources);
            }

            return result;
        }

        private static Grid BuildButtons(
            Window dialog,
            MessageBoxButton button,
            MessageBoxResult defaultResult,
            string text,
            Action<MessageBoxResult> onChoose)
        {
            var grid = new Grid();
            bool isDestructive =
                text.IndexOf("сброс", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("удал", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("очист", StringComparison.OrdinalIgnoreCase) >= 0;
            string confirmStyle = isDestructive ? "BtnDangerAction" : "BtnPrimarySaveAction";

            Button MakeButton(string label, string styleKey, MessageBoxResult res, bool isDefault, bool isCancel)
            {
                var btn = new Button
                {
                    Content = label,
                    Height = 34,
                    IsDefault = isDefault,
                    IsCancel = isCancel
                };
                if (dialog.TryFindResource(styleKey) is Style st)
                    btn.Style = st;
                btn.Click += (_, _) => onChoose(res);
                return btn;
            }

            switch (button)
            {
                case MessageBoxButton.OKCancel:
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
                    var cancelBtn = MakeButton((UiLanguage.UseCatalog ? UiLanguage.Text("Cancel") : "Отмена"), "BtnSecondaryAction", MessageBoxResult.Cancel, defaultResult == MessageBoxResult.Cancel, true);
                    var okBtn = MakeButton("OK", confirmStyle, MessageBoxResult.OK, defaultResult != MessageBoxResult.Cancel, false);
                    Grid.SetColumn(cancelBtn, 0);
                    Grid.SetColumn(okBtn, 2);
                    grid.Children.Add(cancelBtn);
                    grid.Children.Add(okBtn);
                    break;

                case MessageBoxButton.YesNo:
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
                    var noBtn = MakeButton((UiLanguage.UseCatalog ? UiLanguage.Text("No") : "Нет"), "BtnSecondaryAction", MessageBoxResult.No, defaultResult == MessageBoxResult.No, false);
                    var yesBtn = MakeButton((UiLanguage.UseCatalog ? UiLanguage.Text("Yes") : "Да"), confirmStyle, MessageBoxResult.Yes, defaultResult != MessageBoxResult.No, false);
                    Grid.SetColumn(noBtn, 0);
                    Grid.SetColumn(yesBtn, 2);
                    grid.Children.Add(noBtn);
                    grid.Children.Add(yesBtn);
                    break;

                case MessageBoxButton.YesNoCancel:
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
                    var yncCancel = MakeButton((UiLanguage.UseCatalog ? UiLanguage.Text("Cancel") : "Отмена"), "BtnSecondaryAction", MessageBoxResult.Cancel, defaultResult == MessageBoxResult.Cancel, true);
                    var yncNo = MakeButton((UiLanguage.UseCatalog ? UiLanguage.Text("No") : "Нет"), "BtnSecondaryAction", MessageBoxResult.No, defaultResult == MessageBoxResult.No, false);
                    var yncYes = MakeButton((UiLanguage.UseCatalog ? UiLanguage.Text("Yes") : "Да"), confirmStyle, MessageBoxResult.Yes, defaultResult != MessageBoxResult.No && defaultResult != MessageBoxResult.Cancel, false);
                    Grid.SetColumn(yncCancel, 0);
                    Grid.SetColumn(yncNo, 2);
                    Grid.SetColumn(yncYes, 4);
                    grid.Children.Add(yncCancel);
                    grid.Children.Add(yncNo);
                    grid.Children.Add(yncYes);
                    break;

                default:
                    var singleOk = MakeButton("OK", "BtnPrimarySaveAction", MessageBoxResult.OK, true, true);
                    grid.Children.Add(singleOk);
                    break;
            }

            return grid;
        }

        private static string GetDefaultTitle(MessageBoxImage icon) => icon switch
        {
            MessageBoxImage.Error => (UiLanguage.UseCatalog ? UiLanguage.Text("Error") : "Ошибка"),
            MessageBoxImage.Warning => (UiLanguage.UseCatalog ? UiLanguage.Text("Confirm") : "Внимание"),
            MessageBoxImage.Question => (UiLanguage.UseCatalog ? UiLanguage.Text("Confirm") : "Подтверждение"),
            _ => (UiLanguage.UseCatalog ? UiLanguage.Text("Achievement Launcher") : "Уведомление")
        };

        private static (string Glyph, Brush Bg, Brush Border, Brush Foreground) GetIconVisuals(Window? owner, MessageBoxImage icon)
        {
            return icon switch
            {
                MessageBoxImage.Error => (
                    "\uE783",
                    new SolidColorBrush(Color.FromRgb(0x2A, 0x19, 0x1D)),
                    new SolidColorBrush(Color.FromRgb(0x9A, 0x41, 0x4E)),
                    new SolidColorBrush(Color.FromRgb(0xF3, 0xA6, 0xB0))
                ),
                MessageBoxImage.Warning => (
                    "\uE7BA",
                    new SolidColorBrush(Color.FromRgb(0x2B, 0x24, 0x13)),
                    new SolidColorBrush(Color.FromRgb(0xD9, 0x9B, 0x26)),
                    new SolidColorBrush(Color.FromRgb(0xFF, 0xD1, 0x66))
                ),
                MessageBoxImage.Question => (
                    "\uE897",
                    ResolveBrush(owner, "BgAchUnlocked", Color.FromRgb(0x1B, 0x25, 0x36)),
                    ResolveBrush(owner, "AccentBlue", Color.FromRgb(0x3B, 0x82, 0xF6)),
                    ResolveBrush(owner, "AccentBlue", Color.FromRgb(0x3B, 0x82, 0xF6))
                ),
                _ => (
                    "\uE946",
                    ResolveBrush(owner, "BgAchUnlocked", Color.FromRgb(0x1B, 0x25, 0x36)),
                    ResolveBrush(owner, "AccentBlue", Color.FromRgb(0x3B, 0x82, 0xF6)),
                    ResolveBrush(owner, "AccentBlue", Color.FromRgb(0x3B, 0x82, 0xF6))
                )
            };
        }

        private static Brush ResolveBrush(Window? owner, string key, Color fallback)
        {
            if (owner?.TryFindResource(key) is Brush b)
                return b;
            return new SolidColorBrush(fallback);
        }
    }
}