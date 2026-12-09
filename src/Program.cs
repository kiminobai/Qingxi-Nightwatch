using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Qingxi
{
    // Cover prompt (built-in ImageGen, embedded as Qingxi.Cover):
    // Use case: stylized-concept. Asset type: full-bleed desktop RTS title screen cover, 16:9 landscape.
    // Original painterly game key art for a medieval East Asian mountain village defending itself at dusk:
    // on the right half a timber palisade and a tiled-roof gatehouse, a warm glow from paper lanterns,
    // small villagers helping a wounded companion back through the gate, distant pines and terraced blue-green peaks.
    // The bottom left foreground and left two-fifths stay deliberately dark and calm with mist, dark foliage and shadow
    // for an overlaid game title and menu. Elevated three-quarter long shot, crisp illustrated silhouettes, oxidized jade
    // shadows, deep navy, firelight amber, hand-painted brush grain, atmospheric perspective. Strong gameplay-box-art
    // composition without looking like a photograph. No text, no logos, no watermark, no interface.
    static class Program
    {
#if !MACOS
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();
#endif

        [STAThread]
        static void Main(string[] args)
        {
#if !MACOS
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
#endif
#if QA
            if (args.Length == 2 && args[0] == "--render")
            {
                using (var form = new GameForm(false)) form.RenderChecks(args[1]);
                return;
            }
#endif
            Application.Run(new GameForm(true));
        }
    }
}
