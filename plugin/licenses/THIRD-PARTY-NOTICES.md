# Third-party notices

The plugin zip redistributes the following components. Their license texts are in this folder; the designer host folder
(`host/`) also carries the notice files the LibreWPF packages ship themselves (FreeType, HarfBuzz, Unicode data, …).

| Component | Version | License | Where | Text |
| --- | --- | --- | --- | --- |
| LibreWPF (WPF port: PresentationCore, PresentationFramework, WindowsBase, System.Xaml, themes, …) | 0.1.0-preview.69 | MIT | `host/` | [LibreWPF.txt](LibreWPF.txt), [LibreWPF-THIRD-PARTY-NOTICES.txt](LibreWPF-THIRD-PARTY-NOTICES.txt) |
| ProGPU (ProGPU.* assemblies, libprogpu_native*) | 0.1.0-preview.69 | MIT | `host/` | [ProGPU.txt](ProGPU.txt) |
| Silk.NET (Core, Maths, WebGPU, GLFW, Input, Windowing) | 2.23.0 | MIT | `host/` | [Silk.NET.txt](Silk.NET.txt) |
| GLFW (libglfw.3.dylib, via Ultz.Native.GLFW) | 3.4.0 | Zlib | `host/` | [GLFW.txt](GLFW.txt) |
| wgpu-native (libwgpu_native.dylib) | as shipped by Silk.NET.WebGPU.Native.WGPU | MIT or Apache-2.0 | `host/` | [wgpu-native-MIT.txt](wgpu-native-MIT.txt), [wgpu-native-APACHE.txt](wgpu-native-APACHE.txt) |
| Dawn (webgpu_dawn.dylib, libprogpu_native_dawn.dylib) | as shipped by ProGPU.Backend.Dawn | BSD-3-Clause and others | `host/` | [Dawn.txt](Dawn.txt) |
| WebGPUSharp | 0.5.5 | MIT | `host/` | [WebGPUSharp.txt](WebGPUSharp.txt) |
| OpenFontSharp | 1.0.0 | MIT | `host/` | [OpenFontSharp.txt](OpenFontSharp.txt) |
| StbImageSharp | 2.30.15 | Public Domain or MIT | `host/` | [StbImageSharp.txt](StbImageSharp.txt) |
| .NET libraries (System.*, Microsoft.*) | 10.0.x | MIT | `host/`, `wpfmac/` | [dotnet-runtime.txt](dotnet-runtime.txt) |

Not redistributed, only referenced: the designer protocol follows the shapes of OpenDevelop's Designer Out-of-Process
Protocol (lextudio/OpenDevelop, MIT); the offscreen rendering follows LibreWPF's SDK smoke test. No code was copied from either.
