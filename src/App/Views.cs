using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Everytab.Core;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;

namespace Everytab
{
    /// <summary>A card's colours: one accent, used faintly for everything but the marker.</summary>
    internal sealed class Accent
    {
        private static readonly Color[] Profiles =
        {
            Color.FromRgb(0x3B, 0x82, 0xF6), Color.FromRgb(0x22, 0xA0, 0x6B), Color.FromRgb(0xA8, 0x5C, 0xE0),
            Color.FromRgb(0xE0, 0x5D, 0x8A), Color.FromRgb(0x14, 0x9E, 0xA8), Color.FromRgb(0xE0, 0x6C, 0x3A),
        };

        public readonly Brush Marker, Fill, Stroke, Line;

        public Accent(Card card, bool light)
        {
            Color color;
            switch (card.Kind)
            {
                case CardKind.ChromeProfile: color = Profiles[card.Color % Profiles.Length]; break;
                case CardKind.Explorer: color = Color.FromRgb(0xE3, 0xA0, 0x08); break;
                default: color = Color.FromRgb(0x8A, 0x8F, 0x98); break;
            }
            Marker = Solid(color, 255);
            Fill = Solid(color, light ? (byte)16 : (byte)22);
            Stroke = Solid(color, light ? (byte)60 : (byte)56);
            Line = Solid(color, 130);
        }

        private static Brush Solid(Color c, byte alpha)
        {
            var brush = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
            brush.Freeze();
            return brush;
        }
    }

    public sealed class CardView
    {
        internal CardView(Card card, bool light, bool searching)
        {
            var accent = new Accent(card, light);
            Key = card.Key;
            Title = card.Title;
            Subtitle = card.Subtitle;
            Icon = Icons.For(card.ExePath);
            Marker = accent.Marker;
            Fill = accent.Fill;
            Stroke = accent.Stroke;
            Rows = card.Rows.Select(r => new RowView(r, accent.Line, card.Kind == CardKind.OtherApps, searching)).ToList();
        }

        public string Key { get; }
        public string Title { get; }
        public string Subtitle { get; }
        public ImageSource? Icon { get; }
        public Visibility IconVisibility => Icon == null ? Visibility.Collapsed : Visibility.Visible;
        public Brush Marker { get; }
        public Brush Fill { get; }
        public Brush Stroke { get; }
        public List<RowView> Rows { get; }
    }

    public sealed class RowView : INotifyPropertyChanged
    {
        private bool _selected;

        internal RowView(TreeRow tree, Brush line, bool withIcon, bool searching)
        {
            Tree = tree;
            Line = line;
            Icon = withIcon && tree.Item != null ? Icons.For(tree.Item.ExePath) : null;
            // While searching, show why a row matched when its title does not say.
            Detail = searching && tree.Item != null ? tree.Item.Detail : "";
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public TreeRow Tree { get; }
        public Brush Line { get; }
        public string Text => Tree.Text;
        public string Detail { get; }
        public ImageSource? Icon { get; }
        public Visibility IconVisibility => Icon == null ? Visibility.Collapsed : Visibility.Visible;
        public Visibility DetailVisibility => Detail.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        public bool IsQuiet => Tree.Kind != RowKind.Item;
        public FontWeight Weight => Tree.Item != null && Tree.Item.Kind == ItemKind.ChromeTab && Tree.Item.IsActive
            ? FontWeights.SemiBold : FontWeights.Normal;
        public string? Tip => Tree.Item == null ? null : (Tree.Item.Title + Environment.NewLine + Tree.Item.Detail).Trim();
        public bool CanSelect => Tree.Kind != RowKind.Window;
        public string Identity => Tree.Kind + "|" + Tree.Key;

        public bool IsSelected
        {
            get => _selected;
            set
            {
                if (_selected == value) return;
                _selected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            }
        }
    }

    internal static class Icons
    {
        private static readonly Dictionary<string, ImageSource?> Cache = new Dictionary<string, ImageSource?>();

        public static ImageSource? For(string exePath)
        {
            if (exePath.Length == 0) return null;
            if (Cache.TryGetValue(exePath, out var known)) return known;
            ImageSource? image = null;
            try
            {
                using (var icon = Icon.ExtractAssociatedIcon(exePath))
                {
                    if (icon != null)
                    {
                        image = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        image.Freeze();
                    }
                }
            }
            catch (Exception e) when (e is IOException || e is ArgumentException || e is UnauthorizedAccessException) { }
            return Cache[exePath] = image;
        }
    }
}
