using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.Controllers;

namespace LegionMarshal.Core.Boot;

/// <summary>
/// LLT's Spectrum controller requires a screen-capture service (used only by the "screen sync"
/// lighting effect), which LLT's WPF app provides. Until Phase 5 we provide a black frame.
/// </summary>
internal sealed class NullScreenCapture : SpectrumKeyboardBacklightController.IScreenCapture
{
    public void CaptureScreen(ref RGBColor[,] buffer, int width, int height, CancellationToken token)
    {
        if (buffer.GetLength(0) != width || buffer.GetLength(1) != height)
            buffer = new RGBColor[width, height];
    }
}
