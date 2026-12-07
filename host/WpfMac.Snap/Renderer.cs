using System.Windows.Media;
using System.Windows.Media.ProGPU;
using ProGPU.Backend;
using Silk.NET.WebGPU;

namespace WpfMac.Snap;

/// <summary>
/// Renders a laid-out WPF visual offscreen and reads the pixels back as straight RGBA.
/// RenderTargetBitmap still calls the Windows MIL in preview.69, so this follows LibreWPF's own SDK smoke test
/// (src/ProGPU.Wpf.SdkSwitchSmoke/App.xaml.cs): headless composition target, replay, render, ReadPixels.
/// </summary>
public static unsafe class Renderer
{
    public static byte[] RenderRgba(Visual visual, uint width, uint height)
    {
        using var target = ProGpuWpfCompositionTarget.CreateHeadless(TextureFormat.Rgba8Unorm);
        using var texture = new GpuTexture(target.Context, width, height, TextureFormat.Rgba8Unorm,
            TextureUsage.RenderAttachment | TextureUsage.CopySrc, "wpfmac snapshot", 1, GpuTextureAlphaMode.Straight, 1, 1,
            GpuTextureDimension.Dimension2D);
        target.ReplayVisualSubtree(visual, width, height);
        target.Render(width, height, texture.ViewPtr);
        return texture.ReadPixels(0);
    }
}
