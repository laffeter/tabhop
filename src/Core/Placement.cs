using System;

namespace Tabhop.Core
{
    /// <summary>Where the pop-up sits vertically, and how tall it is.</summary>
    public struct Placement
    {
        public double Top, Height;

        /// <summary>
        /// Makes room for expanded cards. Grows downwards, so what was clicked stays under the mouse,
        /// and moves up only when it would leave the screen. Never smaller than when it was opened.
        /// </summary>
        public Placement Grow(double wanted, double screenTop, double screenBottom)
        {
            double margin = (screenBottom - screenTop) * 0.03;
            double height = Math.Max(Height, Math.Min(wanted, screenBottom - screenTop - 2 * margin));
            return new Placement { Height = height, Top = Math.Min(Top, screenBottom - margin - height) };
        }
    }
}
