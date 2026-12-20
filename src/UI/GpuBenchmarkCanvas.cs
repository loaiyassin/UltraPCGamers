using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace GamingPCDoctor.UI
{
    public class GpuBenchStats
    {
        public string RendererName { get; set; }
        public bool UsingHardwareShaders { get; set; }
        public double CurrentFps { get; set; }
        public double AverageFps { get; set; }
        public double Min1PercentFps { get; set; }
        public double FrameTimeMs { get; set; }
        public double ElapsedSeconds { get; set; }
        public int Percent { get; set; }
        public int UltraGpuScore { get; set; }
        public bool IsFinished { get; set; }
        public string Rating { get; set; }
    }

    /// <summary>
    /// Native Hardware-Accelerated OpenGL 3D Raymarching Shader GPU Benchmark & Stress Test Viewport.
    /// Zero external dependencies — binds directly to Windows opengl32.dll & GPU vendor GLSL shader drivers.
    /// </summary>
    public class GpuBenchmarkCanvas : Control
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct PIXELFORMATDESCRIPTOR
        {
            public ushort nSize;
            public ushort nVersion;
            public uint dwFlags;
            public byte iPixelType;
            public byte cColorBits;
            public byte cRedBits, cRedShift, cGreenBits, cGreenShift, cBlueBits, cBlueShift;
            public byte cAlphaBits, cAlphaShift, cAccumBits, cAccumRedBits, cAccumGreenBits, cAccumBlueBits, cAccumAlphaBits;
            public byte cDepthBits, cStencilBits, cAuxBuffers, iLayerType, bReserved;
            public uint dwLayerMask, dwVisibleMask, dwDamageMask;
        }

        private const uint PFD_DRAW_TO_WINDOW = 0x00000004;
        private const uint PFD_SUPPORT_OPENGL = 0x00000020;
        private const uint PFD_DOUBLEBUFFER = 0x00000001;
        private const byte PFD_TYPE_RGBA = 0;
        private const uint GL_COLOR_BUFFER_BIT = 0x00004000;
        private const uint GL_DEPTH_BUFFER_BIT = 0x00000100;
        private const uint GL_TRIANGLES = 0x0004;
        private const uint GL_QUADS = 0x0007;
        private const uint GL_RENDERER = 0x1F01;
        private const uint GL_FRAGMENT_SHADER = 0x8B30;
        private const uint GL_COMPILE_STATUS = 0x8B81;
        private const uint GL_LINK_STATUS = 0x8B82;

        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] private static extern int ChoosePixelFormat(IntPtr hdc, ref PIXELFORMATDESCRIPTOR ppfd);
        [DllImport("gdi32.dll")] private static extern bool SetPixelFormat(IntPtr hdc, int iPixelFormat, ref PIXELFORMATDESCRIPTOR ppfd);
        [DllImport("gdi32.dll")] private static extern bool SwapBuffers(IntPtr hdc);

        [DllImport("opengl32.dll")] private static extern IntPtr wglCreateContext(IntPtr hdc);
        [DllImport("opengl32.dll")] private static extern bool wglMakeCurrent(IntPtr hdc, IntPtr hglrc);
        [DllImport("opengl32.dll")] private static extern bool wglDeleteContext(IntPtr hglrc);
        [DllImport("opengl32.dll")] private static extern IntPtr wglGetProcAddress(string lpszProc);
        [DllImport("opengl32.dll")] private static extern void glViewport(int x, int y, int width, int height);
        [DllImport("opengl32.dll")] private static extern void glClearColor(float r, float g, float b, float a);
        [DllImport("opengl32.dll")] private static extern void glClear(uint mask);
        [DllImport("opengl32.dll")] private static extern void glBegin(uint mode);
        [DllImport("opengl32.dll")] private static extern void glEnd();
        [DllImport("opengl32.dll")] private static extern void glVertex2f(float x, float y);
        [DllImport("opengl32.dll")] private static extern void glColor3f(float r, float g, float b);
        [DllImport("opengl32.dll")] private static extern void glFinish();
        [DllImport("opengl32.dll")] private static extern IntPtr glGetString(uint name);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate uint GlCreateShaderDel(uint type);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlShaderSourceDel(uint shader, int count, string[] strings, int[] length);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlCompileShaderDel(uint shader);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlGetShaderivDel(uint shader, uint pname, out int param);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate uint GlCreateProgramDel();
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlAttachShaderDel(uint program, uint shader);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlLinkProgramDel(uint program);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlGetProgramivDel(uint program, uint pname, out int param);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlUseProgramDel(uint program);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GlGetUniformLocationDel(uint program, string name);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlUniform1fDel(int location, float v0);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlUniform2fDel(int location, float v0, float v1);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlUniform1iDel(int location, int v0);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate bool WglSwapIntervalEXTDel(int interval);

        private volatile bool _running;
        private Thread _renderThread;
        private string _idleText = "ULTRA PC GAMERS — 3D GPU BENCHMARK VIEWPORT\r\nPress Start to run real-time OpenGL 3D GPU Stress & FPS Benchmark";

        public bool IsRunning { get { return _running; } }

        public GpuBenchmarkCanvas()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.FromArgb(8, 12, 18);
        }

        public void SetIdleMessage(string msg)
        {
            _idleText = msg;
            if (!_running) Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_running) return;
            Graphics g = e.Graphics;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(8, 12, 18))) g.FillRectangle(bg, ClientRectangle);
            using (Pen border = new Pen(Theme.AccentCyan, 1)) g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);

            Image logo = BrandAssets.GetLogoMark();
            int textY = Height / 2 - 10;
            if (logo != null && Height > 150)
            {
                int sz = 76;
                g.DrawImage(logo, (Width - sz) / 2, Height / 2 - 96, sz, sz);
                textY = Height / 2 - 4;
            }
            StringFormat sf = new StringFormat();
            sf.Alignment = StringAlignment.Center;
            using (SolidBrush tb = new SolidBrush(Theme.AccentIce))
            {
                g.DrawString(_idleText, Theme.FontSection, tb, new RectangleF(16, textY, Width - 32, 90), sf);
            }
            sf.Dispose();
        }

        /// <summary>
        /// qualityLevel: 1 = 1080p High, 2 = 1440p Ultra, 3 = 4K Extreme Stress
        /// durationSeconds: >0 for timed benchmark, <=0 for continuous stress test until Stop()
        /// </summary>
        public void StartBenchmark(int durationSeconds, int qualityLevel, Action<GpuBenchStats> onUpdate)
        {
            StopBenchmark();
            if (!IsHandleCreated) CreateHandle();
            IntPtr hwnd = Handle;
            _running = true;

            _renderThread = new Thread(delegate()
            {
                RunOpenGlLoop(hwnd, durationSeconds, qualityLevel, onUpdate);
            });
            _renderThread.IsBackground = true;
            _renderThread.Start();
        }

        public void StopBenchmark()
        {
            _running = false;
            if (_renderThread != null && _renderThread.IsAlive)
            {
                try { _renderThread.Join(1500); } catch { }
            }
            _renderThread = null;
            if (IsHandleCreated && !IsDisposed)
            {
                try { BeginInvoke(new Action(delegate { Invalidate(); })); } catch { }
            }
        }

        private void RunOpenGlLoop(IntPtr hwnd, int durationSeconds, int qualityLevel, Action<GpuBenchStats> onUpdate)
        {
            IntPtr hdc = IntPtr.Zero;
            IntPtr hglrc = IntPtr.Zero;
            try
            {
                hdc = GetDC(hwnd);
                PIXELFORMATDESCRIPTOR pfd = new PIXELFORMATDESCRIPTOR();
                pfd.nSize = (ushort)Marshal.SizeOf(typeof(PIXELFORMATDESCRIPTOR));
                pfd.nVersion = 1;
                pfd.dwFlags = PFD_DRAW_TO_WINDOW | PFD_SUPPORT_OPENGL | PFD_DOUBLEBUFFER;
                pfd.iPixelType = PFD_TYPE_RGBA;
                pfd.cColorBits = 32;
                pfd.cDepthBits = 24;

                int pf = ChoosePixelFormat(hdc, ref pfd);
                SetPixelFormat(hdc, pf, ref pfd);
                hglrc = wglCreateContext(hdc);
                wglMakeCurrent(hdc, hglrc);

                // Turn OFF VSync so GPU runs uncapped at full real FPS!
                IntPtr pSwap = wglGetProcAddress("wglSwapIntervalEXT");
                if (pSwap != IntPtr.Zero)
                {
                    WglSwapIntervalEXTDel swapInt = (WglSwapIntervalEXTDel)Marshal.GetDelegateForFunctionPointer(pSwap, typeof(WglSwapIntervalEXTDel));
                    try { swapInt(0); } catch { }
                }

                string renderer = "OpenGL GPU";
                IntPtr rPtr = glGetString(GL_RENDERER);
                if (rPtr != IntPtr.Zero) renderer = Marshal.PtrToStringAnsi(rPtr) ?? "OpenGL GPU";

                // Compile heavy GPU Raymarching + Volumetric Fractal Shader
                uint prog = 0;
                int uTime = -1, uRes = -1, uQuality = -1;
                GlUseProgramDel glUseProgram = null;
                GlUniform1fDel glUniform1f = null;
                GlUniform2fDel glUniform2f = null;
                GlUniform1iDel glUniform1i = null;
                bool hasShaders = TryCompileGpuShader(out prog, out uTime, out uRes, out uQuality, out glUseProgram, out glUniform1f, out glUniform2f, out glUniform1i);

                Stopwatch totalSw = Stopwatch.StartNew();
                Stopwatch frameSw = Stopwatch.StartNew();
                Stopwatch reportSw = Stopwatch.StartNew();
                List<double> frameTimesMs = new List<double>(4096);
                int framesInWindow = 0;
                long totalFrames = 0;
                double liveFps = 0;

                int loadFactor = (qualityLevel == 3) ? 3 : (qualityLevel == 2 ? 2 : 1);

                while (_running)
                {
                    double elapsed = totalSw.Elapsed.TotalSeconds;
                    if (durationSeconds > 0 && elapsed >= durationSeconds) break;

                    int w = Math.Max(320, Width);
                    int h = Math.Max(200, Height);
                    glViewport(0, 0, w, h);
                    glClearColor(0.03f, 0.05f, 0.08f, 1.0f);
                    glClear(GL_COLOR_BUFFER_BIT | GL_DEPTH_BUFFER_BIT);

                    if (hasShaders && prog != 0)
                    {
                        glUseProgram(prog);
                        if (uTime >= 0) glUniform1f(uTime, (float)elapsed);
                        if (uRes >= 0) glUniform2f(uRes, (float)w, (float)h);
                        if (uQuality >= 0) glUniform1i(uQuality, loadFactor);

                        glBegin(GL_QUADS);
                        glVertex2f(-1f, -1f);
                        glVertex2f(1f, -1f);
                        glVertex2f(1f, 1f);
                        glVertex2f(-1f, 1f);
                        glEnd();
                    }
                    else
                    {
                        // Fallback OpenGL 1.1 multi-layer rotating geometry stress
                        DrawFallbackGeometry((float)elapsed, loadFactor);
                    }

                    glFinish();
                    SwapBuffers(hdc);

                    double ft = frameSw.Elapsed.TotalMilliseconds;
                    frameSw.Restart();
                    if (ft > 0.05 && ft < 5000) frameTimesMs.Add(ft);
                    framesInWindow++;
                    totalFrames++;

                    if (reportSw.ElapsedMilliseconds >= 350)
                    {
                        liveFps = framesInWindow / (reportSw.ElapsedMilliseconds / 1000.0);
                        framesInWindow = 0;
                        reportSw.Restart();

                        if (onUpdate != null)
                        {
                            onUpdate(BuildStats(renderer, hasShaders, liveFps, totalFrames, elapsed, durationSeconds, loadFactor, frameTimesMs, false));
                        }
                    }
                }

                double finalElapsed = Math.Max(0.2, totalSw.Elapsed.TotalSeconds);
                if (onUpdate != null)
                {
                    onUpdate(BuildStats(renderer, hasShaders, liveFps, totalFrames, finalElapsed, durationSeconds, loadFactor, frameTimesMs, true));
                }
            }
            catch
            {
                if (onUpdate != null)
                {
                    GpuBenchStats err = new GpuBenchStats();
                    err.RendererName = "OpenGL Initialization Failed";
                    err.IsFinished = true;
                    err.Rating = "Check GPU Driver";
                    onUpdate(err);
                }
            }
            finally
            {
                _running = false;
                try { wglMakeCurrent(IntPtr.Zero, IntPtr.Zero); } catch { }
                try { if (hglrc != IntPtr.Zero) wglDeleteContext(hglrc); } catch { }
                try { if (hdc != IntPtr.Zero) ReleaseDC(hwnd, hdc); } catch { }
                if (IsHandleCreated && !IsDisposed)
                {
                    try { BeginInvoke(new Action(delegate { Invalidate(); })); } catch { }
                }
            }
        }

        private GpuBenchStats BuildStats(string renderer, bool shaders, double curFps, long totalFrames, double elapsed, int durSec, int loadFactor, List<double> fts, bool finished)
        {
            GpuBenchStats s = new GpuBenchStats();
            s.RendererName = renderer;
            s.UsingHardwareShaders = shaders;
            s.CurrentFps = Math.Round(curFps, 1);
            s.AverageFps = Math.Round(totalFrames / Math.Max(0.2, elapsed), 1);
            s.FrameTimeMs = s.AverageFps > 0 ? Math.Round(1000.0 / s.AverageFps, 2) : 0;
            s.ElapsedSeconds = Math.Round(elapsed, 1);
            s.Percent = durSec > 0 ? Math.Min(100, (int)((elapsed / durSec) * 100.0)) : 100;
            s.IsFinished = finished;

            // Compute 1% Low FPS
            if (fts.Count > 20)
            {
                List<double> sorted = new List<double>(fts);
                sorted.Sort();
                int idx99 = Math.Min(sorted.Count - 1, (int)(sorted.Count * 0.99));
                double worst1PctMs = sorted[idx99];
                s.Min1PercentFps = worst1PctMs > 0 ? Math.Round(1000.0 / worst1PctMs, 1) : s.AverageFps;
            }
            else
            {
                s.Min1PercentFps = s.AverageFps;
            }

            // Calibrated Ultra GPU Score scaled by quality load multiplier
            double mult = (loadFactor == 3) ? 2.6 : (loadFactor == 2 ? 1.65 : 1.0);
            s.UltraGpuScore = (int)Math.Round(s.AverageFps * 62.0 * mult);
            s.Rating = s.UltraGpuScore >= 12000 ? "Ultra 4K / High-Refresh Tier"
                     : (s.UltraGpuScore >= 6500 ? "1440p High-End Gaming Tier"
                     : (s.UltraGpuScore >= 3000 ? "1080p Gaming Tier" : "Entry / iGPU Tier"));
            return s;
        }

        private bool TryCompileGpuShader(out uint prog, out int uTime, out int uRes, out int uQuality,
            out GlUseProgramDel useProg, out GlUniform1fDel uni1f, out GlUniform2fDel uni2f, out GlUniform1iDel uni1i)
        {
            prog = 0; uTime = -1; uRes = -1; uQuality = -1;
            useProg = null; uni1f = null; uni2f = null; uni1i = null;
            try
            {
                GlCreateShaderDel glCreateShader = GetGL<GlCreateShaderDel>("glCreateShader");
                GlShaderSourceDel glShaderSource = GetGL<GlShaderSourceDel>("glShaderSource");
                GlCompileShaderDel glCompileShader = GetGL<GlCompileShaderDel>("glCompileShader");
                GlGetShaderivDel glGetShaderiv = GetGL<GlGetShaderivDel>("glGetShaderiv");
                GlCreateProgramDel glCreateProgram = GetGL<GlCreateProgramDel>("glCreateProgram");
                GlAttachShaderDel glAttachShader = GetGL<GlAttachShaderDel>("glAttachShader");
                GlLinkProgramDel glLinkProgram = GetGL<GlLinkProgramDel>("glLinkProgram");
                GlGetProgramivDel glGetProgramiv = GetGL<GlGetProgramivDel>("glGetProgramiv");
                useProg = GetGL<GlUseProgramDel>("glUseProgram");
                GlGetUniformLocationDel glGetUni = GetGL<GlGetUniformLocationDel>("glGetUniformLocation");
                uni1f = GetGL<GlUniform1fDel>("glUniform1f");
                uni2f = GetGL<GlUniform2fDel>("glUniform2f");
                uni1i = GetGL<GlUniform1iDel>("glUniform1i");

                if (glCreateShader == null || useProg == null) return false;

                // Heavy 3D Raymarched Twisted Torus + Procedural Volumetric Fractal Glow Shader (Ultra PC Gamers Cyan/Teal Theme)
                string fragSrc = @"
#version 120
uniform float uTime;
uniform vec2 uRes;
uniform int uQuality;

mat2 rot(float a) {
    float s = sin(a), c = cos(a);
    return mat2(c, -s, s, c);
}

float sdTorus(vec3 p, vec2 t) {
    vec2 q = vec2(length(p.xz) - t.x, p.y);
    return length(q) - t.y;
}

float mapScene(vec3 p) {
    p.xz = rot(uTime * 0.55) * p.xz;
    p.xy = rot(uTime * 0.35) * p.xy;
    vec3 q = p;
    float twist = sin(p.y * 2.5 + uTime) * 0.35;
    q.xz = rot(twist) * q.xz;

    float d1 = sdTorus(q, vec2(1.15, 0.34));
    // FurMark-style high-frequency displacement + folding fractal ribs
    float disp = sin(q.x * 10.0 + uTime * 2.0) * sin(q.y * 10.0) * sin(q.z * 10.0) * 0.08;
    vec3 r = mod(p + 1.5, 3.0) - 1.5;
    float d2 = length(r) - 0.22;
    return min(d1 + disp, d2);
}

vec3 calcNormal(vec3 p) {
    vec2 e = vec2(0.002, 0.0);
    return normalize(vec3(
        mapScene(p + e.xyy) - mapScene(p - e.xyy),
        mapScene(p + e.yxy) - mapScene(p - e.yxy),
        mapScene(p + e.yyx) - mapScene(p - e.yyx)
    ));
}

void main() {
    vec2 uv = (gl_FragCoord.xy - 0.5 * uRes.xy) / uRes.y;
    vec3 ro = vec3(0.0, 0.0, -3.2);
    vec3 rd = normalize(vec3(uv, 1.3));

    int maxSteps = (uQuality == 3) ? 175 : ((uQuality == 2) ? 115 : 68);
    int passes = (uQuality == 3) ? 4 : ((uQuality == 2) ? 2 : 1);

    vec3 finalCol = vec3(0.0);
    for (int k = 0; k < 4; k++) {
        if (k >= passes) break;
        vec3 rdk = normalize(rd + vec3(float(k) * 0.0012, float(k) * -0.0009, 0.0));
        float t = 0.0;
        float glow = 0.0;
        bool hit = false;
        vec3 p = ro;
        for (int i = 0; i < 180; i++) {
            if (i >= maxSteps) break;
            p = ro + rdk * t;
            float d = mapScene(p);
            glow += 0.015 / (0.04 + abs(d) * 3.5);
            if (d < 0.002) { hit = true; break; }
            if (t > 14.0) break;
            t += d * 0.65;
        }
        vec3 col = vec3(0.03, 0.05, 0.08);
        if (hit) {
            vec3 n = calcNormal(p);
            vec3 lightDir = normalize(vec3(sin(uTime), 0.8, -cos(uTime)));
            float diff = max(dot(n, lightDir), 0.0);
            vec3 h = normalize(lightDir - rdk);
            float spec = pow(max(dot(n, h), 0.0), 42.0);
            float fresnel = pow(1.0 - max(dot(n, -rdk), 0.0), 3.0);
            vec3 cyan = vec3(0.086, 0.863, 0.800);   // #16DCCC
            vec3 teal = vec3(0.000, 0.510, 0.659);   // #0082A8
            col = mix(teal, cyan, fresnel) * (0.25 + diff * 0.95) + vec3(0.85, 0.98, 1.0) * spec;
        }
        col += vec3(0.06, 0.65, 0.72) * glow * 0.08;
        finalCol += col;
    }
    finalCol /= float(passes);
    gl_FragColor = vec4(finalCol, 1.0);
}
";
                uint fs = glCreateShader(GL_FRAGMENT_SHADER);
                glShaderSource(fs, 1, new string[] { fragSrc }, null);
                glCompileShader(fs);
                int status = 0;
                glGetShaderiv(fs, GL_COMPILE_STATUS, out status);
                if (status == 0) return false;

                prog = glCreateProgram();
                glAttachShader(prog, fs);
                glLinkProgram(prog);
                glGetProgramiv(prog, GL_LINK_STATUS, out status);
                if (status == 0) return false;

                uTime = glGetUni(prog, "uTime");
                uRes = glGetUni(prog, "uRes");
                uQuality = glGetUni(prog, "uQuality");
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static T GetGL<T>(string name) where T : class
        {
            IntPtr ptr = wglGetProcAddress(name);
            if (ptr == IntPtr.Zero) return null;
            return Marshal.GetDelegateForFunctionPointer(ptr, typeof(T)) as T;
        }

        private static void DrawFallbackGeometry(float t, int loadFactor)
        {
            int rings = 250 * loadFactor;
            glBegin(GL_TRIANGLES);
            for (int i = 0; i < rings; i++)
            {
                float a = t * 1.5f + i * 0.13f;
                float r = 0.25f + 0.55f * (float)Math.Abs(Math.Sin(a * 0.4));
                float x = (float)Math.Cos(a) * r;
                float y = (float)Math.Sin(a) * r;
                glColor3f(0.086f, 0.86f, 0.80f);
                glVertex2f(x, y);
                glColor3f(0.0f, 0.51f, 0.66f);
                glVertex2f(x + 0.08f, y - 0.05f);
                glColor3f(0.46f, 0.81f, 0.92f);
                glVertex2f(x - 0.05f, y + 0.08f);
            }
            glEnd();
        }

        protected override void Dispose(bool disposing)
        {
            StopBenchmark();
            base.Dispose(disposing);
        }
    }
}
