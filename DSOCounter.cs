// DSO Counter: panel encima de Drakensang Online para contar vueltas y materiales. En español e inglés.
// No lee ni modifica el juego: solo mira que ventana esta activa y las teclas que el usuario eligio.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("DSO Counter")]
[assembly: AssemblyProduct("DSO Counter")]
[assembly: AssemblyDescription("Run and material counter for Drakensang Online")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

// Idioma: cada texto va en el codigo como L.T("español", "inglés")
static class L {
  public static bool Ingles;
  public static string T(string es, string en) { return Ingles ? en : es; }
}

static class Win {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [StructLayout(LayoutKind.Sequential)] public struct PUNTO { public int X, Y; public PUNTO(int x, int y) { X = x; Y = y; } }
  [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct MEZCLA { public byte Op, Flags, Alfa, Formato; }
  [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int cb, flags; public IntPtr cur; public int x, y; }
  [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
  [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr tras, int x, int y, int cx, int cy, uint f);
  [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
  [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
  [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
  [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
  [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
  [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
  [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dcPantalla, ref PUNTO pos, ref PUNTO tam, IntPtr dc, ref PUNTO origen, int clave, ref MEZCLA m, int flags);
  [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO c);
  [DllImport("user32.dll")] static extern IntPtr CopyIcon(IntPtr c);
  [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr c);
  [DllImport("user32.dll")] static extern IntPtr SetCursor(IntPtr c);
  [DllImport("user32.dll")] static extern IntPtr LoadCursor(IntPtr inst, IntPtr id);

  public static readonly bool Es = Environment.OSVersion.Platform == PlatformID.Win32NT;
  public static bool Abajo(int k) { return Es && k != 0 && (GetAsyncKeyState(k) & 0x8000) != 0; }
  public static string Titulo(IntPtr h) { var s = new StringBuilder(256); GetWindowText(h, s, 256); return s.ToString(); }
  public static string Programa(IntPtr h) {
    try { uint p; GetWindowThreadProcessId(h, out p); using (var x = Process.GetProcessById((int)p)) return x.ProcessName; } catch { return ""; }
  }
  // primera tecla apretada, sin contar clic izquierdo/derecho ni Ctrl/Shift/Alt/Windows
  public static int Tecla() {
    for (int k = 3; k < 255; k++) {
      if ((k >= 16 && k <= 18) || (k >= 160 && k <= 165) || k == 91 || k == 92) continue;
      if (Abajo(k)) return k;
    }
    return 0;
  }
  static IntPtr visto = IntPtr.Zero, copia = IntPtr.Zero;
  public static void CopiarCursor(Rectangle panel) {   // para mostrar sobre el panel el mismo cursor del juego
    var c = new CURSORINFO(); c.cb = Marshal.SizeOf(typeof(CURSORINFO));
    if (!GetCursorInfo(ref c) || panel.Contains(c.x, c.y)) return;
    if ((c.flags & 1) == 0 || c.cur == IntPtr.Zero || c.cur == visto) return;
    IntPtr n = CopyIcon(c.cur);
    if (n == IntPtr.Zero) return;
    IntPtr viejo = copia; copia = n; visto = c.cur;
    if (viejo != IntPtr.Zero) DestroyIcon(viejo);
  }
  public static void PonerCursor() { SetCursor(copia != IntPtr.Zero ? copia : LoadCursor(IntPtr.Zero, (IntPtr)32512)); }
}

// ---------- Datos: vueltas, textos, controles. Se guardan en contador.json
class Datos {
  public List<int> Rondas = new List<int>();
  public int Pendiente;
  public string TituloP = "Farmeo", Vueltas = "Vueltas", Material = "Materiales", Racha = "Sin drop", Icono = "", Juego = "";
  public int TSumar = 6, TDeshacer = 5, TVuelta = 0;   // TVuelta 0 = mantener la de sumar
  public double Tamano = 1, X = 0.7, Y = 0.8667;
  public string Idioma = "";                           // "es", "en" o "" si todavia no se elige
  public bool Atravesar, Bienvenida;                    // Bienvenida: ya se mostro
  public readonly string Carpeta;
  static readonly UTF8Encoding UTF8 = new UTF8Encoding(false);

  public Datos(string carpeta) { Carpeta = carpeta; Directory.CreateDirectory(carpeta); Cargar(); }
  public string Ruta(string n) { return Path.Combine(Carpeta, n); }

  void Cargar() {
    try {
      var g = (IDictionary<string, object>)new JavaScriptSerializer().DeserializeObject(File.ReadAllText(Ruta("contador.json")));
      object o;
      if (g.TryGetValue("rondas", out o) && o is IEnumerable) foreach (var n in (IEnumerable)o) Rondas.Add(Convert.ToInt32(n));
      if (g.TryGetValue("pendiente", out o)) Pendiente = Convert.ToInt32(o);
      if (!g.TryGetValue("cfg", out o)) return;
      var c = (IDictionary<string, object>)o;
      TituloP = Leer(c, "titulo", TituloP); Vueltas = Leer(c, "vueltas", Vueltas); Material = Leer(c, "material", Material);
      Racha = Leer(c, "racha", Racha); Icono = Leer(c, "icono", Icono); Juego = Leer(c, "juego", Juego);
      Tamano = Leer(c, "tamano", Tamano); X = Leer(c, "x", X); Y = Leer(c, "y", Y);
      Atravesar = Leer(c, "atravesar", Atravesar); Bienvenida = Leer(c, "bienvenida", false);
      Idioma = Leer(c, "idioma", ""); if (Idioma != "en" && Idioma != "es") Idioma = ""; L.Ingles = Idioma == "en";
      if (Leer(c, "controles", 0) == 2) {
        TSumar = Leer(c, "teclaMaterial", TSumar); TDeshacer = Leer(c, "teclaDeshacer", TDeshacer); TVuelta = Leer(c, "teclaVuelta", TVuelta);
      }
    } catch { }
  }
  static T Leer<T>(IDictionary<string, object> c, string k, T def) {
    object o;
    try { return c.TryGetValue(k, out o) && o != null ? (T)Convert.ChangeType(o, typeof(T), System.Globalization.CultureInfo.InvariantCulture) : def; } catch { return def; }
  }
  public void Guardar() {
    try {
      var j = new JavaScriptSerializer();
      var cfg = new Dictionary<string, object> {
        {"titulo", TituloP}, {"vueltas", Vueltas}, {"material", Material}, {"racha", Racha}, {"icono", Icono}, {"juego", Juego},
        {"teclaMaterial", TSumar}, {"teclaDeshacer", TDeshacer}, {"teclaVuelta", TVuelta}, {"controles", 2},
        {"tamano", Tamano}, {"x", X}, {"y", Y}, {"atravesar", Atravesar}, {"bienvenida", Bienvenida}, {"idioma", Idioma} };
      File.WriteAllText(Ruta("contador.json"), j.Serialize(new Dictionary<string, object> { {"rondas", Rondas}, {"pendiente", Pendiente}, {"cfg", cfg} }), UTF8);
      // esto es lo que lee rondas.html en OBS
      File.WriteAllText(Ruta("rondas.js"), "window.RONDAS = " + j.Serialize(new Dictionary<string, object> {
        {"rondas", Rondas}, {"pendiente", Pendiente}, {"titulo", TituloP}, {"vueltas", Vueltas}, {"material", Material}, {"racha", Racha}, {"icono", Icono} }) + ";", UTF8);
    } catch { }   // si OBS lo esta leyendo justo ahora, se guarda en el proximo cambio
  }
  // al cambiar de idioma se traducen los nombres que el usuario no haya personalizado
  public void PonerIdioma(string i) {
    Idioma = i; L.Ingles = i == "en";
    TituloP = Traducir(TituloP, "Farmeo", "Farming"); Vueltas = Traducir(Vueltas, "Vueltas", "Runs");
    Material = Traducir(Material, "Materiales", "Materials"); Racha = Traducir(Racha, "Sin drop", "No drop");
    Guardar();
  }
  static string Traducir(string v, string es, string en) { return v == es || v == en ? L.T(es, en) : v; }
  public int Total { get { return Rondas.Sum(); } }
  public int RachaActual { get { int r = 0; if (Pendiente == 0) for (int i = Rondas.Count - 1; i >= 0 && Rondas[i] == 0; i--) r++; return r; } }
  public void Terminar() { Rondas.Add(Pendiente); Pendiente = 0; }
  public void Deshacer() {   // quita un material marcado; si no hay, reabre la ultima vuelta
    if (Pendiente > 0) Pendiente--;
    else if (Rondas.Count > 0) { Pendiente = Rondas[Rondas.Count - 1]; Rondas.RemoveAt(Rondas.Count - 1); }
  }
  public void Reiniciar() {   // guarda un resumen de la sesion y parte de cero
    if (Rondas.Count > 0) try {
      File.AppendAllText(Ruta("historial.txt"), string.Format("{0:yyyy-MM-dd HH:mm}  {1}  {5}: {2}  {3}: {4}\r\n", DateTime.Now, TituloP, Rondas.Count, Material, Total, Vueltas), UTF8);
    } catch { }
    Rondas.Clear(); Pendiente = 0;
  }
  // accion: 0 sumar, 1 deshacer, 2 terminar vuelta. Si otra accion ya usaba la tecla, se intercambian
  public void Asignar(int accion, int k) {
    int[] t = { TSumar, TDeshacer, TVuelta };
    for (int i = 0; i < 3; i++) if (k != 0 && i != accion && t[i] == k) t[i] = t[accion];
    t[accion] = k;
    for (int i = 0; i < 2; i++) if (t[i] == 0) t[i] = new[] { 6, 5, 4 }.First(x => !t.Contains(x));   // estas dos nunca quedan sin tecla
    TSumar = t[0]; TDeshacer = t[1]; TVuelta = t[2];
  }
  public static string Nombre(int k) {
    switch (k) {
      case 0: return L.T("Mantener la de sumar", "Hold the add key");
      case 4: return L.T("Clic de la rueda", "Wheel click");
      case 5: return L.T("Mouse: lateral trasero", "Mouse: back side button");
      case 6: return L.T("Mouse: lateral delantero", "Mouse: forward side button");
      case 32: return L.T("Espacio", "Space");
      case 13: return "Enter";
      case 107: return L.T("Teclado numérico +", "Numpad +");
      case 109: return L.T("Teclado numérico -", "Numpad -");
    }
    if (k >= 96 && k <= 105) return L.T("Teclado numérico ", "Numpad ") + (k - 96);
    return Regex.Replace(((Keys)k).ToString(), @"^D(\d)$", "$1");
  }
  public static bool SeEscribe(int k) { return k == 32 || (k >= 48 && k <= 90) || (k >= 96 && k <= 111) || k >= 186; }
}

// ---------- Dibujo del panel (lo usan el panel y la vista previa de los ajustes)
class Pintor {
  public const int W = 472, H = 143;
  readonly Datos d;
  readonly Image fondo = Recurso("panel.png"), no = Recurso("ranura-no.png"), si = Recurso("ranura-si.png");
  Image icono; string iconoVisto = "";
  static readonly FontFamily fuente = Familia();
  static readonly Color Crema = Color.FromArgb(229, 200, 138);

  public Pintor(Datos d) { this.d = d; }
  static FontFamily Familia() { try { return new FontFamily("Tahoma"); } catch { return FontFamily.GenericSansSerif; } }
  public static Image Recurso(string n) { using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(n)) return new Bitmap(s); }
  public static Image Abrir(string ruta) { using (var m = new MemoryStream(File.ReadAllBytes(ruta))) using (var i = Image.FromStream(m)) return new Bitmap(i); }

  static GraphicsPath Letras(string t, float px, bool negrita) {
    var p = new GraphicsPath();
    var est = negrita && fuente.IsStyleAvailable(FontStyle.Bold) ? FontStyle.Bold : FontStyle.Regular;
    if (!string.IsNullOrEmpty(t)) p.AddString(t, fuente, (int)est, px, PointF.Empty, StringFormat.GenericTypographic);
    return p;
  }
  // texto centrado en (cx, linea base) que se achica si no cabe; devuelve el ancho
  static float Texto(Graphics g, string t, float px, float cx, float baseY, float max, Color c, bool negrita = false, bool izquierda = false) {
    using (var p = Letras(t, px, negrita)) {
      if (p.PointCount == 0) return 0;
      var b = p.GetBounds();
      float k = Math.Min(1, max / b.Width), asc = px * fuente.GetCellAscent(FontStyle.Regular) / fuente.GetEmHeight(FontStyle.Regular);
      using (var m = new Matrix()) {
        m.Translate(izquierda ? cx : cx - b.Width * k / 2, baseY); m.Scale(k, k); m.Translate(-b.X, -asc);
        p.Transform(m);
      }
      using (var s1 = new Pen(Color.FromArgb(70, 0, 0, 0), 5) { LineJoin = LineJoin.Round }) g.DrawPath(s1, p);
      using (var s2 = new Pen(Color.FromArgb(190, 0, 0, 0), 2.2f) { LineJoin = LineJoin.Round }) g.DrawPath(s2, p);
      using (var br = new SolidBrush(c)) g.FillPath(br, p);
      return b.Width * k;
    }
  }
  static float Ancho(string t, float px) { using (var p = Letras(t, px, false)) return p.PointCount == 0 ? 0 : p.GetBounds().Width; }

  public Bitmap Dibujar(float escala, string aviso = null, float golpeMat = 1, float golpeVuelta = 1) {
    var bmp = new Bitmap(Math.Max(1, (int)Math.Round(W * escala)), Math.Max(1, (int)Math.Round(H * escala)), PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(bmp)) {
      g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
      g.ScaleTransform(escala, escala);
      g.DrawImage(fondo, 0, 0, W, H);
      Texto(g, aviso ?? d.TituloP, 14, 236, 21, 196, Crema);
      Texto(g, d.Vueltas, 12, 86, 43, 134, Crema);
      Texto(g, d.Material, 12, 236, 43, 154, Crema);
      Texto(g, d.Racha, 12, 386, 43, 134, Crema);
      Texto(g, d.Rondas.Count.ToString(), 32, 86, 77, 130, Crema);
      int r = d.RachaActual;
      Texto(g, r.ToString(), 32, 386, 77, 130, r >= 5 ? Color.FromArgb(255, 122, 98) : Crema);
      Centro(g, golpeMat);
      int ini = Math.Max(0, d.Rondas.Count - 10);
      for (int i = 0; ini + i < d.Rondas.Count; i++) {
        int n = d.Rondas[ini + i]; bool ultima = ini + i == d.Rondas.Count - 1;
        var est = g.Save();
        float x = 20.3f + i * 43.6f, y = 92.5f, z = ultima ? golpeVuelta : 1;
        g.TranslateTransform(x + 19.5f, y + 19.5f); g.ScaleTransform(z, z); g.TranslateTransform(-19.5f, -19.5f);
        g.DrawImage(n > 0 ? si : no, 0, 0, 39, 39);
        Texto(g, n.ToString(), 20, 19.5f, 26.5f, 32, n > 0 ? Color.FromArgb(239, 255, 220) : Color.FromArgb(255, 179, 163), true);
        g.Restore(est);
      }
    }
    return bmp;
  }
  void Centro(Graphics g, float z) {
    if (d.Icono != iconoVisto) { iconoVisto = d.Icono; icono = null; try { if (d.Icono != "") icono = Abrir(d.Ruta(d.Icono)); } catch { } }
    string t = d.Total.ToString(), mas = d.Pendiente > 0 ? "+" + d.Pendiente : "";
    float a = Ancho(t, 36), b = mas == "" ? 0 : Ancho(mas, 20) + 8, c = icono == null ? 0 : 43, total = a + b + c, k = Math.Min(1, 152 / total) * z;
    var est = g.Save();
    g.TranslateTransform(236, 66); g.ScaleTransform(k, k); g.TranslateTransform(-total / 2, 0);
    if (icono != null) {
      float e = Math.Min(36f / icono.Width, 36f / icono.Height), w = icono.Width * e, h = icono.Height * e;
      g.DrawImage(icono, (36 - w) / 2, -h / 2, w, h);
    }
    Texto(g, t, 36, c, 12.5f, 999, Color.FromArgb(255, 233, 168), false, true);
    if (mas != "") Texto(g, mas, 20, c + a + 8, 8, 999, Color.FromArgb(123, 224, 123), false, true);
    g.Restore(est);
  }
}

// ---------- El panel que va encima del juego
class Panel_ : Form {
  readonly Datos d; readonly Pintor pintor;
  public bool Moviendo; string aviso; int avisoHasta;
  int tMat = -9999, tVuelta = -9999; Size pantalla;
  const int DURA = 380;

  public Panel_(Datos d, Pintor p) {
    this.d = d; pintor = p;
    Text = "DSO Counter"; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
  }
  protected override bool ShowWithoutActivation { get { return true; } }
  protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08080000 | (d != null && d.Atravesar && !Moviendo ? 0x20 : 0); return c; } }

  public void Estilo() {
    int e = Win.GetWindowLong(Handle, -20) | 0x08080000;
    e = d.Atravesar && !Moviendo ? e | 0x20 : e & ~0x20;
    Win.SetWindowLong(Handle, -20, e);
  }
  float Escala { get { return (float)(Screen.PrimaryScreen.Bounds.Width / 1920.0 * d.Tamano); } }
  Point Lugar(Size s) {
    var b = Screen.PrimaryScreen.Bounds; double x = d.X * b.Width, y = d.Y * b.Height;
    if (d.X >= 0 && d.X < 1) x = Math.Max(0, Math.Min(x, b.Width - s.Width));     // que no se salga de la pantalla
    if (d.Y >= 0 && d.Y < 1) y = Math.Max(0, Math.Min(y, b.Height - s.Height));
    return new Point((int)Math.Round(x), (int)Math.Round(y));
  }
  static float Golpe(int desde, float tam) { float t = (Environment.TickCount - desde) / (float)DURA; return t < 0 || t >= 1 ? 1 : 1 + (tam - 1) * (1 - t) * (1 - t); }
  public void Animar(bool vuelta) { if (vuelta) tVuelta = Environment.TickCount; else tMat = Environment.TickCount; }
  public void Avisar(string t, int ms = 1600) { aviso = t; avisoHasta = Environment.TickCount + ms; Pintar(); }
  public void Tic() {
    int a = Environment.TickCount;
    if (aviso != null && !Moviendo && a - avisoHasta > 0) { aviso = null; Pintar(); }
    else if (a - tMat < DURA + 60 || a - tVuelta < DURA + 60) Pintar();
    else if (Screen.PrimaryScreen.Bounds.Size != pantalla) Pintar();
  }
  public void Pintar() {
    if (!Win.Es || !IsHandleCreated) return;
    pantalla = Screen.PrimaryScreen.Bounds.Size;
    using (var b = pintor.Dibujar(Escala, Moviendo ? L.T("Arrástrame", "Drag me") : aviso, Golpe(tMat, 1.45f), Golpe(tVuelta, 1.8f))) {
      IntPtr dc = Win.GetDC(IntPtr.Zero), mem = Win.CreateCompatibleDC(dc), h = b.GetHbitmap(Color.FromArgb(0)), viejo = Win.SelectObject(mem, h);
      try {
        var l = Moviendo ? Location : Lugar(b.Size);
        var pos = new Win.PUNTO(l.X, l.Y); var tam = new Win.PUNTO(b.Width, b.Height); var cero = new Win.PUNTO(0, 0);
        var mz = new Win.MEZCLA { Op = 0, Flags = 0, Alfa = 255, Formato = 1 };
        Win.UpdateLayeredWindow(Handle, dc, ref pos, ref tam, mem, ref cero, 0, ref mz, 2);
      } finally { Win.SelectObject(mem, viejo); Win.DeleteObject(h); Win.DeleteDC(mem); Win.ReleaseDC(IntPtr.Zero, dc); }
    }
  }
  protected override void WndProc(ref Message m) {
    switch (m.Msg) {
      case 0x84: m.Result = (IntPtr)(Moviendo ? 2 : 1); return;               // al mover, todo el panel es "barra de titulo"
      case 0x20: if (!Moviendo) { Win.PonerCursor(); m.Result = (IntPtr)1; return; } break;
      case 0x21: m.Result = (IntPtr)3; return;                                // no le quita el foco al juego
      case 0x232:                                                             // termino de arrastrar
        base.WndProc(ref m);
        var b = Screen.PrimaryScreen.Bounds; d.X = Left / (double)b.Width; d.Y = Top / (double)b.Height; d.Guardar(); return;
      case 0xA3: return;                                                      // doble clic: no maximizar
    }
    base.WndProc(ref m);
  }
}

// ---------- Actualizaciones: mira la ultima version publicada en GitHub. Nunca se instala sin que el usuario lo pida
class Actualizador {
  public const string REPO = "PhamNukz/DSO-Counter";
  public const string PAGINA = "https://github.com/" + REPO + "/releases/latest";
#if PRUEBA
  public static string Api = "", Prefijo = "http://localhost";
#else
  const string Api = "https://api.github.com/repos/" + REPO + "/releases/latest", Prefijo = "https://github.com/" + REPO + "/releases/download/";
#endif
  public static readonly Version Actual = Assembly.GetExecutingAssembly().GetName().Version;
  public Version Nueva; public string Notas = "", Error = ""; string url, sha; long tam;
  public string Texto { get { return Nueva == null ? "" : Nueva.ToString(3); } }

  static WebClient Cliente() {
    ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2, GitHub lo exige
    var w = new WebClient { Encoding = Encoding.UTF8 }; w.Headers["User-Agent"] = "DSOCounter/" + Actual.ToString(3); return w;
  }
  public bool Buscar() {   // true si hay una version mas nueva
    Error = "";
    try {
      string t; using (var w = Cliente()) t = w.DownloadString(Api);
      var g = (IDictionary<string, object>)new JavaScriptSerializer().DeserializeObject(t);
      Version v; if (!Version.TryParse(((string)g["tag_name"]).TrimStart('v', 'V'), out v)) return false;
      v = new Version(v.Major, v.Minor, Math.Max(0, v.Build), 0);
      if (v <= Actual) return false;
      foreach (IDictionary<string, object> a in (IEnumerable)g["assets"]) {
        if (!((string)a["name"]).EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
        string u = (string)a["browser_download_url"]; object dg;
        if (!u.StartsWith(Prefijo, StringComparison.OrdinalIgnoreCase)) continue;
        url = u; tam = Convert.ToInt64(a["size"]);
        sha = a.TryGetValue("digest", out dg) && dg is string && ((string)dg).StartsWith("sha256:") ? ((string)dg).Substring(7) : null;
        Notas = EnIdioma(g.ContainsKey("body") ? g["body"] as string ?? "" : ""); Nueva = v; return true;
      }
    } catch (Exception e) { Error = e.Message; }
    return false;
  }
  // las notas vienen en dos partes: "## Español" y "## English"
  public static string EnIdioma(string n) {
    var m = Regex.Match(n, "^## " + L.T("Español", "English") + @"\s*\n(.*?)(?=^## |\z)", RegexOptions.Multiline | RegexOptions.Singleline);
    return (m.Success ? m.Groups[1].Value : n).Trim();
  }
  // descarga, comprueba y reemplaza el programa. El .exe en uso no se puede borrar, pero si renombrar
  public void Instalar(string exe) {
    byte[] b; using (var w = Cliente()) b = w.DownloadData(url);
    if (b.Length != tam || b.Length < 2 || b[0] != 'M' || b[1] != 'Z') throw new Exception(L.T("La descarga llegó incompleta.", "The download was incomplete."));
    if (sha == null) throw new Exception(L.T("GitHub no entregó la huella del archivo para comprobarlo.", "GitHub did not provide the file hash to verify it."));
    using (var h = SHA256.Create()) if (!BitConverter.ToString(h.ComputeHash(b)).Replace("-", "").Equals(sha, StringComparison.OrdinalIgnoreCase)) throw new Exception(L.T("La descarga no coincide con la publicada.", "The download does not match the published file."));
    string nuevo = exe + ".nuevo", viejo = exe + ".viejo";
    File.WriteAllBytes(nuevo, b);
    if (File.Exists(viejo)) File.Delete(viejo);
    File.Move(exe, viejo);
    try { File.Move(nuevo, exe); } catch { File.Move(viejo, exe); throw; }
  }
}

// ---------- Ventana de ajustes (y bienvenida la primera vez)
class Ajustes : Form {
  readonly Datos d; readonly Pintor pintor; readonly App app;
  readonly Button[] bTecla = new Button[3]; Label nota; readonly PictureBox vista = new PictureBox();
  Button bMover; int capturando = -1; bool soltar; readonly float k; int y;
  static readonly Color Fondo = Color.FromArgb(28, 24, 18), Crema = Color.FromArgb(229, 200, 138), Claro = Color.FromArgb(255, 233, 168);

  int S(int v) { return (int)Math.Round(v * k); }
  public Ajustes(Datos d, Pintor p, App app, bool primera) {
    this.d = d; pintor = p; this.app = app;
    using (var g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
    Text = primera ? L.T("Bienvenido a DSO Counter", "Welcome to DSO Counter") : L.T("Ajustes de DSO Counter", "DSO Counter settings");
    AutoScaleMode = AutoScaleMode.None; Font = new Font("Tahoma", S(13), GraphicsUnit.Pixel);
    BackColor = Fondo; ForeColor = Crema; FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; TopMost = true;
    StartPosition = FormStartPosition.CenterScreen; Icon = App.Icono; DoubleBuffered = true;
    y = S(12);
    vista.SetBounds(S(20), y, S(472), S(143)); vista.BackColor = Fondo; Controls.Add(vista); y += S(150);
    if (!primera && app.Act != null && app.Act.Nueva != null) {
      var u = Boton(L.T("Hay una versión nueva (", "New version available (") + app.Act.Texto + L.T("): actualizar", "): update"), app.Actualizar); u.SetBounds(S(20), y, S(472), S(34)); u.BackColor = Color.FromArgb(40, 88, 44); Controls.Add(u); y += S(40);
    }
    if (primera) {
      Parrafo(L.T("Cuenta tus vueltas y los materiales que te dropean. Elige cómo vas a contar y listo: el panel aparece solo al entrar al juego.", "Count your runs and the materials you get. Choose how you want to count and you're set: the panel shows up when you enter the game."));
      y += S(4);
    }
    Titulo_(L.T("Controles", "Controls"));
    Fila2(Boton(L.T("Mi mouse tiene botones laterales", "My mouse has side buttons"), () => Preset(6, 5, 0)), Boton(L.T("Solo teclado (F8 y F7)", "Keyboard only (F8 and F7)"), () => Preset(119, 118, 0)));
    string[] ac = { L.T("Sumar un material", "Add a material"), L.T("Deshacer", "Undo"), L.T("Terminar la vuelta", "Finish the run") };
    for (int i = 0; i < 3; i++) { int n = i; bTecla[i] = Boton("", () => Capturar(n)); Fila(ac[i], bTecla[i]); }
    nota = Parrafo("", 2); PintarTeclas();
    Titulo_(L.T("Qué cuentas", "What you count"));
    Campo("Material", d.Material, t => d.Material = t);
    Campo(L.T("Título (mapa, jefe...)", "Title (map, boss...)"), d.TituloP, t => d.TituloP = t);
    if (!primera) { Campo(L.T("Nombre de las vueltas", "Name for runs"), d.Vueltas, t => d.Vueltas = t); Campo(L.T("Nombre de la racha", "Name for the dry streak"), d.Racha, t => d.Racha = t); }
    var ic = new Panel { Size = new Size(S(290), S(30)) };
    var b1 = Boton(L.T("Elegir imagen...", "Choose image..."), ElegirIcono); b1.SetBounds(0, 0, S(200), S(30));
    var b2 = Boton(L.T("Quitar", "Remove"), () => { d.Icono = ""; Cambio(); }); b2.SetBounds(S(208), 0, S(82), S(30));
    ic.Controls.Add(b1); ic.Controls.Add(b2); Fila(L.T("Icono del material", "Material icon"), ic);
    if (!primera) {
      Titulo_("Panel");
      var idi = Lista(); idi.Items.Add("Español"); idi.Items.Add("English"); idi.SelectedIndex = L.Ingles ? 1 : 0;
      idi.SelectedIndexChanged += (o, e) => { string i = idi.SelectedIndex == 1 ? "en" : "es"; BeginInvoke((Action)(() => app.CambiarIdioma(i))); };
      Fila(L.T("Idioma", "Language"), idi);
      var tam = new TrackBar { Minimum = 12, Maximum = 32, Value = Math.Max(12, Math.Min(32, (int)Math.Round(d.Tamano * 20))), TickStyle = TickStyle.None, AutoSize = false, Size = new Size(S(290), S(28)), BackColor = Fondo };
      tam.ValueChanged += (o, e) => { d.Tamano = tam.Value / 20.0; Cambio(); }; Fila(L.T("Tamaño", "Size"), tam);
      var juego = Lista();
      LlenarJuegos(juego); Fila(L.T("Contar dentro de", "Count inside"), juego);
      var ch = new CheckBox { Text = L.T("Los clics atraviesan el panel y llegan al juego", "Clicks go through the panel to the game"), Checked = d.Atravesar, AutoSize = true, Location = new Point(S(20), y + S(2)) };
      ch.CheckedChanged += (o, e) => { d.Atravesar = ch.Checked; app.Panel.Estilo(); d.Guardar(); }; Controls.Add(ch); y += S(28);
      bMover = Boton(L.T("Mover panel", "Move panel"), () => app.Mover());
      Fila2(bMover, Boton(L.T("Volver a su lugar", "Reset position"), () => { d.X = 0.7; d.Y = 0.8667; Cambio(); }));
      Fila2(Boton(L.T("Copiar enlace para OBS", "Copy OBS link"), CopiarOBS), Boton(L.T("Partir de cero", "Start over"), app.ConfirmarCero));
    }
    y += S(6);
    var ok = Boton(primera ? L.T("Empezar", "Start") : L.T("Listo", "Done"), Close); ok.SetBounds(S(20), y, S(472), S(38)); ok.Font = new Font(Font, FontStyle.Bold); ok.BackColor = Color.FromArgb(96, 70, 34); Controls.Add(ok); y += S(44);
    Parrafo(L.T("Para volver aquí: icono +1 junto al reloj, o Ctrl+Shift+E dentro del juego.  v", "To come back here: +1 icon by the clock, or Ctrl+Shift+E in game.  v") + Actualizador.Actual.ToString(3));
    int alto = y + S(6), max = Screen.PrimaryScreen.WorkingArea.Height - S(50);
    if (alto > max) { AutoScroll = true; ClientSize = new Size(S(512) + SystemInformation.VerticalScrollBarWidth, max); }   // pantallas chicas
    else ClientSize = new Size(S(512), alto);
    PintarVista();
  }
  void Titulo_(string t) { y += S(6); Controls.Add(new Label { Text = t, AutoSize = true, ForeColor = Claro, Font = new Font("Tahoma", S(16), GraphicsUnit.Pixel), Location = new Point(S(18), y) }); y += S(27); }
  Label Parrafo(string t, int lineas = 0) {
    int h = lineas > 0 ? S(17) * lineas : TextRenderer.MeasureText(t, Font, new Size(S(472), 999), TextFormatFlags.WordBreak).Height + S(2);
    var l = new Label { Text = t, ForeColor = Color.FromArgb(180, 158, 112), Bounds = new Rectangle(S(18), y, S(476), h) }; Controls.Add(l); y += h + S(2); return l;
  }
  Button Boton(string t, Action a) {
    var b = new BotonB { Text = t, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(58, 44, 26), ForeColor = Color.FromArgb(246, 227, 180), Size = new Size(S(290), S(30)), Cursor = Cursors.Hand, UseVisualStyleBackColor = false };
    b.FlatAppearance.BorderColor = Color.FromArgb(168, 131, 74); b.FlatAppearance.MouseOverBackColor = Color.FromArgb(90, 68, 39);
    b.Click += (o, e) => a(); return b;
  }
  class BotonB : Button { public BotonB() { SetStyle(ControlStyles.Selectable, false); } }   // sin foco: el teclado no los activa mientras se elige una tecla
  void Fila(string t, Control c) {
    Controls.Add(new Label { Text = t, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, Bounds = new Rectangle(S(18), y, S(180), S(30)) });
    c.Location = new Point(S(202), y + (S(30) - c.Height) / 2); Controls.Add(c); y += S(35);
  }
  ComboBox Lista() { return new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(14, 12, 9), ForeColor = Claro, Size = new Size(S(290), S(28)) }; }
  void Fila2(Control a, Control b) { a.SetBounds(S(20), y, S(232), S(30)); b.SetBounds(S(260), y, S(232), S(30)); Controls.Add(a); Controls.Add(b); y += S(36); }
  void Campo(string t, string v, Action<string> poner) {
    var x = new TextBox { Text = v, MaxLength = 28, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.FromArgb(14, 12, 9), ForeColor = Claro, Width = S(290) };
    x.TextChanged += (o, e) => { poner(x.Text); Cambio(); }; Fila(t, x);
  }
  void Cambio() { d.Guardar(); app.Panel.Pintar(); PintarVista(); }
  public void PintarVista() {
    float e = k; var viejo = vista.Image; var demo = pintor.Dibujar(e); vista.Image = demo; if (viejo != null) viejo.Dispose();
  }
  void Preset(int sumar, int des, int vuelta) { capturando = -1; d.TSumar = sumar; d.TDeshacer = des; d.TVuelta = vuelta; PintarTeclas(); d.Guardar(); }
  void PintarTeclas() {
    int[] t = { d.TSumar, d.TDeshacer, d.TVuelta };
    for (int i = 0; i < 3; i++) bTecla[i].Text = Datos.Nombre(t[i]);
    bool chat = t.Any(Datos.SeEscribe);
    nota.Text = chat ? L.T("Ojo: esa tecla también contará cuando escribas en el chat del juego. Una como F8 es más segura.", "Careful: that key will also count when you type in the game chat. One like F8 is safer.")
      : L.T("Haz clic en un control y aprieta la tecla o botón que quieras. En \"Terminar la vuelta\", Esc vuelve a mantener la de sumar.", "Click a control and press the key or button you want. In \"Finish the run\", Esc goes back to holding the add key.");
    nota.ForeColor = chat ? Color.FromArgb(255, 150, 110) : Color.FromArgb(180, 158, 112);
  }
  void Capturar(int n) { PintarTeclas(); capturando = n; soltar = true; ActiveControl = null; bTecla[n].Text = L.T("Aprieta una tecla o botón...", "Press a key or button..."); }
  public bool Capturando { get { return capturando >= 0; } }
  public void TicCaptura() {
    int t = Win.Tecla();
    if (soltar) { if (t == 0) soltar = false; return; }
    if (t == 0) return;
    if (t != 27) d.Asignar(capturando, t); else if (capturando == 2) d.Asignar(2, 0);
    capturando = -1; PintarTeclas(); d.Guardar();
  }
  protected override bool ProcessCmdKey(ref Message m, Keys t) { return Capturando || base.ProcessCmdKey(ref m, t); }
  public void PintarMover() { if (bMover != null) bMover.Text = app.Panel.Moviendo ? L.T("Fijar aquí", "Lock here") : L.T("Mover panel", "Move panel"); }
  void ElegirIcono() {
    using (var f = new OpenFileDialog { Filter = L.T("Imágenes", "Images") + "|*.png;*.jpg;*.jpeg;*.gif;*.bmp" }) {
      if (f.ShowDialog(this) != DialogResult.OK) return;
      try {
        Pintor.Abrir(f.FileName).Dispose();
        string n = "icono-" + DateTime.Now.ToString("yyyyMMddHHmmss") + Path.GetExtension(f.FileName).ToLower();
        File.Copy(f.FileName, d.Ruta(n)); d.Icono = n; Cambio();
      } catch { MessageBox.Show(this, L.T("No pude abrir esa imagen. Prueba con un PNG o JPG.", "I couldn't open that image. Try a PNG or JPG."), Text); }
    }
  }
  void LlenarJuegos(ComboBox c) {
    c.Items.Add(L.T("Drakensang (automático)", "Drakensang (automatic)")); c.SelectedIndex = 0;
    var l = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var p in Process.GetProcesses()) try { if (p.MainWindowHandle != IntPtr.Zero && p.Id != Process.GetCurrentProcess().Id) l.Add(p.ProcessName); } catch { }
    if (d.Juego != "") l.Add(d.Juego);
    foreach (var n in l) { c.Items.Add(n); if (n == d.Juego) c.SelectedItem = n; }
    c.SelectedIndexChanged += (o, e) => { d.Juego = c.SelectedIndex == 0 ? "" : (string)c.SelectedItem; d.Guardar(); };
  }
  void CopiarOBS() {
    app.PrepararOBS();
    try { Clipboard.SetText(new Uri(d.Ruta("rondas.html")).AbsoluteUri); } catch { }
    MessageBox.Show(this, L.T("Enlace copiado. En OBS agrega una fuente \"Navegador\", pégalo en URL y usa ancho 472 y alto 143.", "Link copied. In OBS add a \"Browser\" source, paste it in URL and set width 472 and height 143."), "OBS");
  }
}

// ---------- Primera pregunta: el idioma
class ElegirIdioma : Form {
  public string Elegido = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es" ? "es" : "en";   // si cierra sin elegir
  public ElegirIdioma() {
    float k; using (var g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
    Func<int, int> S = v => (int)Math.Round(v * k);
    Text = "DSO Counter"; Icon = App.Icono; AutoScaleMode = AutoScaleMode.None; Font = new Font("Tahoma", S(15), GraphicsUnit.Pixel);
    BackColor = Color.FromArgb(28, 24, 18); ForeColor = Color.FromArgb(255, 233, 168); FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = MinimizeBox = false; TopMost = true;
    StartPosition = FormStartPosition.CenterScreen; ClientSize = new Size(S(380), S(150));
    Controls.Add(new Label { Text = "Elige tu idioma\nChoose your language", TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(0, S(14), S(380), S(48)) });
    string[,] op = { { "es", "Español" }, { "en", "English" } };
    for (int i = 0; i < 2; i++) {
      string c = op[i, 0];
      var b = new Button { Text = op[i, 1], FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(58, 44, 26), Bounds = new Rectangle(S(20 + i * 176), S(82), S(164), S(46)), Cursor = Cursors.Hand };
      b.FlatAppearance.BorderColor = Color.FromArgb(168, 131, 74); b.FlatAppearance.MouseOverBackColor = Color.FromArgb(90, 68, 39);
      b.Click += (o, e) => { Elegido = c; DialogResult = DialogResult.OK; }; Controls.Add(b);
    }
  }
}

// ---------- Aplicacion: icono junto al reloj, teclas y deteccion del juego
class App : ApplicationContext {
  public static Icon Icono; public readonly Panel_ Panel; public readonly Datos D; readonly Pintor pintor;
  readonly NotifyIcon bandeja; readonly System.Windows.Forms.Timer reloj = new System.Windows.Forms.Timer { Interval = 15 };
  readonly EventWaitHandle senal; Ajustes aj; int tics;
  public Actualizador Act; ToolStripItem mAct; bool avisar, avisoVersion, buscando; readonly Stopwatch desde = Stopwatch.StartNew();
  IntPtr vista = (IntPtr)(-1), juego = IntPtr.Zero; bool enJuego; readonly Dictionary<string, bool> antes = new Dictionary<string, bool>();
  readonly Stopwatch mantener = new Stopwatch(); const int MANTENER_MS = 500;
  static readonly Regex JUEGO = new Regex("^(dro_client|thinclient|drakensang)", RegexOptions.IgnoreCase);
  static readonly Regex OTROS = new Regex("^(chrome|msedge|firefox|zen|opera|opera_gx|brave|vivaldi|explorer|obs64|obs32|discord|claude|notepad|code|powershell|steam|steamwebhelper)$", RegexOptions.IgnoreCase);

  public App(Datos d, EventWaitHandle s) {
    D = d; senal = s; pintor = new Pintor(d); Panel = new Panel_(d, pintor); MainForm = null;
    PrepararOBS(); D.Guardar();
    if (D.Idioma == "") using (var e = new ElegirIdioma()) { e.ShowDialog(); D.PonerIdioma(e.Elegido); }
    bandeja = new NotifyIcon { Icon = Icono, Text = "DSO Counter", ContextMenuStrip = Menu_(), Visible = true };
    bandeja.DoubleClick += (o, e) => Abrir(false);
    bandeja.BalloonTipClicked += (o, e) => { if (avisoVersion) { avisoVersion = false; Actualizar(); } };
    var h = Panel.Handle;   // crea la ventana sin mostrarla
    reloj.Tick += (o, e) => Tic(); reloj.Start();
    if (!D.Bienvenida) Abrir(true);
    Buscar(false);
  }
  ContextMenuStrip Menu_() {
    var m = new ContextMenuStrip();
    m.Items.Add(L.T("Ajustes", "Settings"), null, (o, e) => Abrir(false));
    m.Items.Add(L.T("Mover panel", "Move panel"), null, (o, e) => Mover());
    m.Items.Add(L.T("Partir de cero", "Start over"), null, (o, e) => ConfirmarCero());
    m.Items.Add(new ToolStripSeparator());
    mAct = m.Items.Add("", null, (o, e) => { if (Act != null) Actualizar(); else Buscar(true); }); TextoAct();
    m.Items.Add(L.T("Salir", "Exit"), null, (o, e) => Salir());
    return m;
  }
  void TextoAct() { mAct.Text = Act == null ? L.T("Buscar actualizaciones", "Check for updates") : L.T("Actualizar a la versión ", "Update to version ") + Act.Texto; }
  public void CambiarIdioma(string i) {
    if (i == D.Idioma) return;
    D.PonerIdioma(i); bandeja.ContextMenuStrip = Menu_(); Panel.Pintar();
    if (aj != null) { aj.Close(); Abrir(false); }
  }
  void Buscar(bool manual) {   // en segundo plano, para no trabar el juego
    if (buscando) return;
    buscando = true; desde.Restart();
    var sc = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
    ThreadPool.QueueUserWorkItem(z => {
      var a = new Actualizador(); bool hay = a.Buscar();
      sc.Post(q => {
        buscando = false;
        if (hay) { if (Act == null || Act.Nueva != a.Nueva) avisar = true; Act = a; TextoAct(); if (manual) Actualizar(); }
        else if (manual) MessageBox.Show(a.Error == "" ? L.T("Ya tienes la última versión (", "You already have the latest version (") + Actualizador.Actual.ToString(3) + ")." : L.T("No pude consultar GitHub:\n", "Could not reach GitHub:\n") + a.Error, "DSO Counter");
      }, null);
    });
  }
  public void Actualizar() {
    if (Act == null) return;
    string notas = Act.Notas.Trim(); if (notas.Length > 600) notas = notas.Substring(0, 600) + "...";
    if (MessageBox.Show(L.T("Versión ", "Version ") + Act.Texto + (notas == "" ? "" : "\n\n" + notas) + "\n\n" + L.T("El contador se cierra y vuelve a abrirse solo. Tus vueltas y ajustes se mantienen. ¿Actualizar ahora?", "The counter will close and reopen by itself. Your runs and settings are kept. Update now?"), "DSO Counter", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
    string exe = Assembly.GetExecutingAssembly().Location;
    try { D.Guardar(); Cursor.Current = Cursors.WaitCursor; Act.Instalar(exe); }
    catch (Exception e) {
      if (MessageBox.Show(L.T("No se pudo actualizar: ", "Could not update: ") + e.Message + "\n\n" + L.T("¿Abrir la página para descargarla a mano?", "Open the page to download it manually?"), "DSO Counter", MessageBoxButtons.YesNo) == DialogResult.Yes) Process.Start(Actualizador.PAGINA);
      return;
    }
    Process.Start(exe, "--actualizado"); Salir();
  }
  public void PrepararOBS() {   // deja en la carpeta de datos lo que usa la fuente de OBS
    foreach (var n in new[] { "rondas.html", "panel.png", "ranura-no.png", "ranura-si.png" }) try {
      using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(n)) using (var f = File.Create(D.Ruta(n))) s.CopyTo(f);
    } catch { }
  }
  void Abrir(bool primera) {
    if (aj != null) { aj.Activate(); return; }
    aj = new Ajustes(D, pintor, this, primera);
    aj.FormClosed += (o, e) => {
      aj = null; if (Panel.Moviendo) Mover();
      if (primera) { D.Bienvenida = true; D.Guardar(); avisoVersion = false; bandeja.ShowBalloonTip(5000, L.T("Todo listo", "All set"), L.T("Entra al juego y el panel aparece solo. Los ajustes quedan en este icono.", "Enter the game and the panel shows up. Settings are in this icon."), ToolTipIcon.None); }
      vista = (IntPtr)(-1);
    };
    aj.Show(); aj.Activate(); vista = (IntPtr)(-1);
  }
  public void Mover() {
    Panel.Moviendo = !Panel.Moviendo; Panel.Estilo(); Capa(); Panel.Pintar();
    if (aj != null) aj.PintarMover();
    else if (Panel.Moviendo) { avisoVersion = false; bandeja.ShowBalloonTip(3000, L.T("Mover panel", "Move panel"), L.T("Arrástralo y elige de nuevo \"Mover panel\" para fijarlo.", "Drag it, then choose \"Move panel\" again to lock it."), ToolTipIcon.None); }
  }
  public void ConfirmarCero() {
    if (MessageBox.Show(L.T("¿Borrar las vueltas de esta sesión? El resumen queda en historial.txt.", "Clear this session's runs? A summary is kept in historial.txt."), "DSO Counter", MessageBoxButtons.YesNo) == DialogResult.Yes) { D.Reiniciar(); Refrescar(); }
  }
  void Salir() { reloj.Stop(); bandeja.Visible = false; D.Guardar(); ExitThread(); }
  void Refrescar() { D.Guardar(); Panel.Pintar(); if (aj != null) aj.PintarVista(); }

  bool EsJuego(IntPtr v) {
    string p = Win.Programa(v);
    if (D.Juego != "") return string.Equals(p, D.Juego, StringComparison.OrdinalIgnoreCase);
    return JUEGO.IsMatch(p) || (p != "" && !OTROS.IsMatch(p) && p != Process.GetCurrentProcess().ProcessName && Win.Titulo(v).IndexOf("Drakensang", StringComparison.OrdinalIgnoreCase) >= 0);
  }
  void Capa() {   // encima del juego; si usas otra ventana, queda detras de ella; sin juego, no se ve
    bool ver = enJuego || Panel.Moviendo || aj != null || (juego != IntPtr.Zero && Win.IsWindow(juego) && !Win.IsIconic(juego));
    if (!ver) { if (Panel.Visible) Panel.Hide(); return; }
    if (!Panel.Visible) { Panel.Show(); Panel.Estilo(); Panel.Pintar(); }
    const uint F = 0x13;
    if (enJuego || Panel.Moviendo || aj != null) { Win.SetWindowPos(Panel.Handle, (IntPtr)(-1), 0, 0, 0, 0, F); return; }
    Win.SetWindowPos(Panel.Handle, (IntPtr)(-2), 0, 0, 0, 0, F);
    IntPtr v = Win.GetForegroundWindow();
    if (v != IntPtr.Zero && v != Panel.Handle && (Win.GetWindowLong(v, -20) & 8) == 0) Win.SetWindowPos(Panel.Handle, v, 0, 0, 0, 0, F);
  }
  bool Recien(string n, bool ahora) { bool a; antes.TryGetValue(n, out a); antes[n] = ahora; return ahora && !a; }

  void Tic() {
    tics++;
    if (senal != null && senal.WaitOne(0)) Abrir(false);
    IntPtr v = Win.GetForegroundWindow();
    if (v != vista || tics % 66 == 0) {
      enJuego = v != IntPtr.Zero && EsJuego(v);
      if (enJuego) juego = v;
      vista = v; Capa();
    }
    Panel.Tic();
    if (desde.Elapsed.TotalHours >= 6) Buscar(false);
    if (avisar && !enJuego && aj == null) {   // nunca en medio de la partida
      avisar = false; avisoVersion = true;
      bandeja.ShowBalloonTip(8000, L.T("Hay una versión nueva", "New version available"), L.T("Haz clic aquí para actualizar a la ", "Click here to update to ") + Act.Texto + ".", ToolTipIcon.None);
    }
    if (enJuego && tics % 4 == 0) Win.CopiarCursor(Panel.Bounds);
    if (aj != null && aj.Capturando) { aj.TicCaptura(); mantener.Reset(); return; }
    bool combo = Win.Abajo(0x11) && Win.Abajo(0x10);   // Ctrl + Shift
    Teclas(Win.Abajo(D.TSumar), Win.Abajo(D.TDeshacer), Win.Abajo(D.TVuelta), enJuego && !combo);
    if (Recien("e", combo && Win.Abajo(0x45)) && enJuego) Abrir(false);
  }
  // Toque corto = material; mantenida = vuelta (o la vuelta con su propia tecla)
  public void Teclas(bool sumar, bool deshacer, bool vuelta, bool activo) {
    bool propia = D.TVuelta != 0, rs = Recien("s", sumar), rd = Recien("d", deshacer), rv = Recien("v", propia && vuelta);
    if (!activo) { mantener.Reset(); return; }
    if (rv) Vuelta();
    if (rd) { D.Deshacer(); Panel.Avisar(L.T("Deshecho", "Undone")); Refrescar(); }
    if (rs) { if (propia) Material(); else mantener.Restart(); }
    if (!mantener.IsRunning) return;
    if (!sumar) { mantener.Reset(); Material(); }
    else if (mantener.ElapsedMilliseconds >= MANTENER_MS) { mantener.Reset(); Vuelta(); }
  }
  void Material() { D.Pendiente++; Panel.Animar(false); Refrescar(); }
  void Vuelta() { D.Terminar(); Panel.Animar(true); Refrescar(); }
}

static class Programa {
  static string CarpetaDatos() {   // si hay un contador.json junto al programa se usa esa carpeta; si no, la del usuario
    string aqui = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), apps = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    if (File.Exists(Path.Combine(aqui, "contador.json"))) return aqui;
    string mia = Path.Combine(apps, "DSOCounter"), vieja = Path.Combine(apps, "ContadorDeFarmeo");
    try {   // la primera version se llamaba Contador de Farmeo: traer sus vueltas y ajustes
      if (!File.Exists(Path.Combine(mia, "contador.json")) && File.Exists(Path.Combine(vieja, "contador.json"))) {
        Directory.CreateDirectory(mia);
        foreach (var f in Directory.GetFiles(vieja)) File.Copy(f, Path.Combine(mia, Path.GetFileName(f)), true);
      }
    } catch { }
    return mia;
  }
  static bool AnteriorAbierta() { try { using (Mutex.OpenExisting("ContadorDeFarmeo")) return true; } catch { return false; } }
  [STAThread]
  static void Main(string[] args) {
#if PRUEBA
    Prueba.Correr(args[0]);
#else
    bool nuevo;
    using (var senal = new EventWaitHandle(false, EventResetMode.AutoReset, "DSOCounterAjustes"))
    using (var m = new Mutex(true, "DSOCounter", out nuevo)) {
      if (!nuevo && args.Contains("--actualizado")) try { nuevo = m.WaitOne(15000); } catch (AbandonedMutexException) { nuevo = true; }   // esperar a que cierre la anterior
      if (!nuevo) { senal.Set(); return; }   // ya esta abierto: mostrar los ajustes
      try { File.Delete(Assembly.GetExecutingAssembly().Location + ".viejo"); } catch { }
      Win.SetProcessDPIAware();
      Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
      while (AnteriorAbierta())
        if (MessageBox.Show("Cierra primero \"Contador de Farmeo\" desde su icono +1 junto al reloj.\n\nFirst close \"Contador de Farmeo\" from its +1 icon by the clock.", "DSO Counter", MessageBoxButtons.RetryCancel) == DialogResult.Cancel) return;
      try {
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icono.ico")) App.Icono = new Icon(s);
        Application.Run(new App(new Datos(CarpetaDatos()), senal));
      } catch (Exception e) { MessageBox.Show(L.T("El contador se detuvo:\n", "The counter stopped:\n") + e, "DSO Counter"); }
    }
#endif
  }
}
