using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // A bitmap drawn to fit, for the game icons the library keeps.
    public class ImageView : ThemedControl
    {
        private Image _image;

        public ImageView() { TabStop = false; Size = new Size(16, 16); }

        public Image Image
        {
            get { return _image; }
            set { _image = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_image == null) return;
            var g = Prep(e);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(_image, new Rectangle(0, 0, Width, Height));
            base.OnPaint(e);
        }
    }
}
