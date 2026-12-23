using System;
using System.Windows;
using System.Windows.Media;

namespace Everytab
{
    /// <summary>Draws the connecting lines to the left of a tree row.</summary>
    public sealed class TreeLines : FrameworkElement
    {
        private const double Step = 18, Inset = 8;

        public static readonly DependencyProperty RowProperty = DependencyProperty.Register(
            nameof(Row), typeof(RowView), typeof(TreeLines),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

        public RowView? Row
        {
            get => (RowView?)GetValue(RowProperty);
            set => SetValue(RowProperty, value);
        }

        protected override Size MeasureOverride(Size available) => new Size((Row?.Tree.Depth ?? 1) * Step + 4, 0);

        protected override void OnRender(DrawingContext dc)
        {
            if (Row == null) return;
            var pen = new Pen(Row.Line, 1);
            double height = ActualHeight, middle = Math.Floor(height / 2) + 0.5;
            if (Row.Tree.Depth > 1 && Row.Tree.ParentContinues)
                dc.DrawLine(pen, new Point(Inset + 0.5, 0), new Point(Inset + 0.5, height));
            double x = (Row.Tree.Depth - 1) * Step + Inset + 0.5;
            dc.DrawLine(pen, new Point(x, 0), new Point(x, Row.Tree.IsLast ? middle : height));
            dc.DrawLine(pen, new Point(x, middle), new Point(x + 9, middle));
        }
    }
}
