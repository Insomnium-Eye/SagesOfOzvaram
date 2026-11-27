using System;
using System.IO;
using System.Runtime.InteropServices;

namespace SagesOfOzvaram
{
    /// <summary>
    /// Cross-platform clipboard text reader, via SDL2's own clipboard functions - used by the
    /// in-game dev console (Ctrl+V, see Game1.HandleConsoleInput) so a command can be pasted
    /// instead of retyped. Was previously a raw Win32 P/Invoke (user32/kernel32's
    /// OpenClipboard/GetClipboardData) - that only ever worked on Windows, and had no OS guard at
    /// all (unlike GameLogger's own AttachConsole, which does), so calling it on Linux/macOS threw
    /// an unhandled DllNotFoundException straight out of Update and crashed the whole game the
    /// first time anyone pressed Ctrl+V in the console - reported directly, with the exact crash
    /// log. Rewritten against SDL2 instead: SDL2 is already a hard dependency of this MonoGame
    /// DesktopGL project (it's the windowing/event backend - see Program.cs's SdlGamePlatform),
    /// so its clipboard functions are available on every platform this game already runs on, and
    /// (unlike System.Windows.Forms.Clipboard, the reason the original Win32 version avoided the
    /// "normal" .NET API in the first place) SDL_GetClipboardText has no Single-Threaded-Apartment
    /// requirement to work around. Every native call is still wrapped defensively - if SDL's
    /// library can't be found/loaded, or a symbol is missing, or anything else goes wrong, GetText
    /// just returns null (paste silently does nothing) instead of ever crashing again.
    /// </summary>
    public static class SystemClipboard
    {
        private delegate IntPtr SDL_GetClipboardTextDelegate();
        private delegate void SDL_freeDelegate(IntPtr mem);

        private static SDL_GetClipboardTextDelegate _getClipboardText;
        private static SDL_freeDelegate _free;
        private static bool _initAttempted;

        /// <summary>
        /// Where this project's own build already places the exact SDL2 binary for the current
        /// OS/architecture (see the MonoGame.Framework.DesktopGL package's own native assets,
        /// copied to bin/&lt;TFM&gt;/runtimes/&lt;rid&gt;/native/ at build time) - a fully explicit
        /// fallback that doesn't depend on guessing how .NET's own native-library probing resolves
        /// a bare "SDL2" name, in case that guess (tried first, see EnsureLoaded) doesn't pan out
        /// on some platform/.NET version combination.
        /// </summary>
        private static string GetBundledSdlPath()
        {
            string rid, fileName;
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                rid = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "win-arm64" : "win-x64";
                fileName = "SDL2.dll";
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                rid = "osx";
                fileName = "libSDL2-2.0.0.dylib";
            }
            else
            {
                rid = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "linux-arm64" : "linux-x64";
                fileName = "libSDL2-2.0.so.0";
            }

            return Path.Combine(AppContext.BaseDirectory, "runtimes", rid, "native", fileName);
        }

        private static void EnsureLoaded()
        {
            if (_initAttempted)
                return;
            _initAttempted = true;

            try
            {
                // Try the bare logical name first - this is the same name MonoGame's own internal
                // SDL calls use, so if .NET's native-library resolution already finds it for THAT
                // (the game wouldn't be running at all otherwise), it should find it here too.
                if (!NativeLibrary.TryLoad("SDL2", out IntPtr handle))
                    NativeLibrary.TryLoad(GetBundledSdlPath(), out handle);

                if (handle == IntPtr.Zero)
                    return;

                if (NativeLibrary.TryGetExport(handle, "SDL_GetClipboardText", out IntPtr getPtr))
                    _getClipboardText = Marshal.GetDelegateForFunctionPointer<SDL_GetClipboardTextDelegate>(getPtr);
                if (NativeLibrary.TryGetExport(handle, "SDL_free", out IntPtr freePtr))
                    _free = Marshal.GetDelegateForFunctionPointer<SDL_freeDelegate>(freePtr);
            }
            catch
            {
                // Missing library, missing symbol, a marshaling problem, anything - GetText below
                // just finds _getClipboardText still null and returns null. Never crash the game
                // over a clipboard nicety.
            }
        }

        /// <summary>The clipboard's current text, or null if it's empty, holds something other than text, or couldn't be read for any reason (SDL unavailable, nothing on the clipboard, ...) - a paste attempt that gets null is simply a no-op, same as the original Win32 version's own documented behavior.</summary>
        public static string GetText()
        {
            EnsureLoaded();
            if (_getClipboardText == null)
                return null;

            try
            {
                IntPtr ptr = _getClipboardText();
                if (ptr == IntPtr.Zero)
                    return null;

                string text = Marshal.PtrToStringUTF8(ptr);
                _free?.Invoke(ptr);
                return string.IsNullOrEmpty(text) ? null : text;
            }
            catch
            {
                return null;
            }
        }
    }
}
