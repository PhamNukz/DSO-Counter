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
[assembly: AssemblyVersion(Edicion.Numero)]
[assembly: AssemblyFileVersion(Edicion.Numero)]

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

// Un material anterior, con sus vueltas. Se guardan en materiales.json
class Anterior {
  public string Nombre { get; set; } public string Foto { get; set; } public string Titulo { get; set; }
  public string Desde { get; set; } public string Hasta { get; set; } public List<int> Rondas { get; set; } public List<int> Tiempos { get; set; } public int Meta { get; set; } public int Pendiente { get; set; }
  public int Total { get { return Rondas.Sum() + Pendiente; } }
}

static class Edicion { public const string Numero = "1.3.3.0"; }   // unico lugar donde se cambia la version

// ---------- Datos: vueltas, textos, controles. Se guardan en contador.json
class Datos {
  public List<int> Rondas = new List<int>();
  public int Pendiente;
  public string TituloP = "Farmeo", Vueltas = "Vueltas", Material = "Materiales", Racha = "Sin drop", Icono = "", Juego = "", Desde = "";
  public List<Anterior> Anteriores = new List<Anterior>();
  public List<int> Tiempos = new List<int>();          // segundos de cada vuelta, a la par de Rondas; 0 = no se midio
  public int Meta, Recuperado;                          // Meta 0 = sin meta. Recuperado: segundos de la vuelta que se reabrio
  // avisos
  public string BonoNombre = L.T("Bono", "Buff"), EventoNombre = ""; public int BonoMin = 30, TBono = 0; public DateTime Evento = DateTime.MinValue;
  public bool Diario, Sonido = true; public string DiarioHora = "";
  // tiempo de la vuelta y resumen que se despliega al terminarla
  public bool VerTiempo = true, VerResumen = true, HaciaArriba = true, ArribaOBS = true; public int Espera = 5, ResumenSeg = 6, Ultimas = 5;
  public double CronoBase; public long CronoDesde, BonoFin; public Dictionary<string, object> ResumenOBS;   // lo que necesita OBS para seguir los relojes por su cuenta
  public int TSumar = 6, TDeshacer = 5, TVuelta = 0;   // TVuelta 0 = mantener la de sumar
  public double Tamano = 1, X = 0.7, Y = 0.8667;
  public string Idioma = "";                           // "es", "en" o "" si todavia no se elige
  public bool Atravesar, Bienvenida;                    // Bienvenida: ya se mostro
  public readonly string Carpeta;
  static readonly UTF8Encoding UTF8 = new UTF8Encoding(false);

  public Datos(string carpeta) { Carpeta = carpeta; Directory.CreateDirectory(carpeta); Cargar();
    try { Anteriores = new JavaScriptSerializer().Deserialize<List<Anterior>>(File.ReadAllText(Ruta("materiales.json"))) ?? Anteriores; Anteriores.RemoveAll(a => a == null || a.Rondas == null); } catch { }
  }
  public string Ruta(string n) { return Path.Combine(Carpeta, n); }

  void Cargar() {
    try {
      var g = (IDictionary<string, object>)new JavaScriptSerializer().DeserializeObject(File.ReadAllText(Ruta("contador.json")));
      object o;
      if (g.TryGetValue("rondas", out o) && o is IEnumerable) foreach (var n in (IEnumerable)o) Rondas.Add(Convert.ToInt32(n));
      if (g.TryGetValue("tiempos", out o) && o is IEnumerable) foreach (var n in (IEnumerable)o) Tiempos.Add(Convert.ToInt32(n));
      Tiempos = Parejo(Tiempos, Rondas.Count);
      if (g.TryGetValue("pendiente", out o)) Pendiente = Convert.ToInt32(o);
      if (!g.TryGetValue("cfg", out o)) return;
      var c = (IDictionary<string, object>)o;
      TituloP = Leer(c, "titulo", TituloP); Vueltas = Leer(c, "vueltas", Vueltas); Material = Leer(c, "material", Material);
      Racha = Leer(c, "racha", Racha); Icono = Leer(c, "icono", Icono); Juego = Leer(c, "juego", Juego); Desde = Leer(c, "desde", ""); Meta = Math.Max(0, Leer(c, "meta", 0));
      BonoNombre = Leer(c, "bonoNombre", L.T("Bono", "Buff")); BonoMin = Math.Max(1, Leer(c, "bonoMin", BonoMin)); TBono = Leer(c, "teclaBono", 0);
      EventoNombre = Leer(c, "eventoNombre", ""); DateTime.TryParseExact(Leer(c, "evento", ""), "yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out Evento);
      Diario = Leer(c, "diario", false); DiarioHora = Leer(c, "diarioHora", ""); Sonido = Leer(c, "sonido", true);
      VerTiempo = Leer(c, "verTiempo", true); Espera = Math.Max(0, Leer(c, "espera", 5)); VerResumen = Leer(c, "verResumen", true); HaciaArriba = Leer(c, "haciaArriba", true); ArribaOBS = Leer(c, "arribaOBS", HaciaArriba);
      ResumenSeg = Math.Max(2, Leer(c, "resumenSeg", 6)); Ultimas = Math.Max(1, Leer(c, "ultimas", 5));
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
        {"tamano", Tamano}, {"x", X}, {"y", Y}, {"atravesar", Atravesar}, {"bienvenida", Bienvenida}, {"idioma", Idioma}, {"desde", Desde}, {"meta", Meta},
        {"bonoNombre", BonoNombre}, {"bonoMin", BonoMin}, {"teclaBono", TBono}, {"eventoNombre", EventoNombre}, {"evento", Evento == DateTime.MinValue ? "" : Evento.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)},
        {"diario", Diario}, {"diarioHora", DiarioHora}, {"sonido", Sonido},
        {"verTiempo", VerTiempo}, {"espera", Espera}, {"verResumen", VerResumen}, {"haciaArriba", HaciaArriba}, {"arribaOBS", ArribaOBS}, {"resumenSeg", ResumenSeg}, {"ultimas", Ultimas} };
      File.WriteAllText(Ruta("contador.json"), j.Serialize(new Dictionary<string, object> { {"rondas", Rondas}, {"tiempos", Tiempos}, {"pendiente", Pendiente}, {"cfg", cfg} }), UTF8);
      // esto es lo que lee rondas.html en OBS
      File.WriteAllText(Ruta("rondas.js"), "window.RONDAS = " + j.Serialize(new Dictionary<string, object> {
        {"rondas", Rondas}, {"pendiente", Pendiente}, {"titulo", TituloP}, {"vueltas", Vueltas}, {"material", Material}, {"racha", Racha}, {"icono", Icono}, {"meta", Meta}, {"bajo", new[] { BajoMaterial, BajoVueltas, BajoRacha }},
        {"tiempo", VerTiempo}, {"cronoBase", CronoBase}, {"cronoDesde", CronoDesde}, {"bonoFin", BonoFin}, {"arriba", ArribaOBS}, {"resumen", VerResumen ? ResumenOBS : null} }) + ";", UTF8);
    } catch { }   // si OBS lo esta leyendo justo ahora, se guarda en el proximo cambio
  }
  // al cambiar de idioma se traducen los nombres que el usuario no haya personalizado
  public void PonerIdioma(string i) {
    Idioma = i; L.Ingles = i == "en";
    TituloP = Traducir(TituloP, "Farmeo", "Farming"); Vueltas = Traducir(Vueltas, "Vueltas", "Runs");
    Material = Traducir(Material, "Materiales", "Materials"); Racha = Traducir(Racha, "Sin drop", "No drop"); BonoNombre = Traducir(BonoNombre, "Bono", "Buff");
    Guardar();
  }
  static string Traducir(string v, string es, string en) { return v == es || v == en ? L.T(es, en) : v; }
  public int Total { get { return Rondas.Sum(); } }
  static List<int> Parejo(List<int> t, int n) { t = new List<int>(t ?? new List<int>()); while (t.Count < n) t.Insert(0, 0); if (t.Count > n) t.RemoveRange(0, t.Count - n); return t; }
  // duracion tipica: la mediana, para que una pausa larga no la infle
  public static int Tipica(List<int> t) { var v = (t ?? new List<int>()).Where(x => x > 0).OrderBy(x => x).ToList(); return v.Count == 0 ? 0 : (v[(v.Count - 1) / 2] + v[v.Count / 2]) / 2; }
  public static double PorHora(List<int> r, List<int> t) {
    int tip = Tipica(t); if (tip == 0) return -1;
    var c = Enumerable.Range(0, Math.Min(r.Count, t.Count)).Where(i => t[i] > 0).Select(i => r[i]).ToList(); return c.Average() * 3600 / tip;
  }
  public static string Reloj(int seg) { return seg >= 3600 ? string.Format("{0}:{1:00}:{2:00}", seg / 3600, seg / 60 % 60, seg % 60) : string.Format("{0}:{1:00}", seg / 60, seg % 60); }
  // las cuatro celdas del resumen de la ultima vuelta: titulo, valor, detalle y tono (1 bueno, -1 malo, 0 normal)
  public string[][] Resumen() {
    int n = Rondas.Count - 1, t = Tiempos[n], antes = Tipica(Tiempos.Take(n).ToList()), tip = Tipica(Tiempos), dif = antes - t;
    var ult = Rondas.Skip(Math.Max(0, Rondas.Count - Ultimas)).ToList(); double prom = ult.Average(), previo = n == 0 ? Rondas[n] : Rondas.Take(n).Skip(Math.Max(0, n - Ultimas)).Average();
    bool compara = t > 0 && antes > 0 && dif != 0;
    return new[] {
      new[] { L.T("Tardaste", "Run time"), t == 0 ? "--" : Reloj(t), !compara ? "" : Reloj(Math.Abs(dif)) + (dif > 0 ? L.T(" más rápido", " faster") : L.T(" más lento", " slower")), !compara ? "0" : dif > 0 ? "1" : "-1" },
      new[] { L.T("Conseguiste", "You got"), "+" + Rondas[n], Rondas[n] == 0 && RachaActual > 1 ? RachaActual + L.T(" seguidas sin drop", " in a row, no drop") : Material, Rondas[n] == 0 ? "-1" : Rondas[n] >= previo ? "1" : "0" },
      new[] { L.T("Tu promedio", "Your average"), tip == 0 ? "--" : Reloj(tip), L.T("por vuelta", "per run"), "0" },
      new[] { ult.Count == 1 ? L.T("Última vuelta", "Last run") : L.T("Últimas ", "Last ") + ult.Count, prom.ToString("0.#"), L.T("por vuelta", "per run"), "0" } };
  }
  public static string[][] ResumenEjemplo() {
    return new[] { new[] { L.T("Tardaste", "Run time"), "3:05", L.T("0:12 más rápido", "0:12 faster"), "1" }, new[] { L.T("Conseguiste", "You got"), "+4", L.T("Ejemplo", "Example"), "1" }, new[] { L.T("Tu promedio", "Your average"), "3:17", L.T("por vuelta", "per run"), "0" }, new[] { L.T("Últimas 5", "Last 5"), "2.8", L.T("por vuelta", "per run"), "0" } };
  }
  // vueltas que faltan para la meta segun el promedio; -1 si aun no se puede saber
  public int Faltan { get { int f = Meta - Total - Pendiente; return Meta == 0 ? -1 : f <= 0 ? 0 : Total == 0 ? -1 : (int)Math.Ceiling(f / (Total / (double)Rondas.Count)); } }
  // la linea chica bajo cada numero del panel
  public string BajoMaterial { get { return Meta == 0 ? "" : Faltan == 0 ? L.T("¡Meta lista!", "Goal reached!") : Faltan < 0 ? L.T("meta ", "goal ") + Meta : L.T("faltan ~", "~") + Faltan + " " + Vueltas.ToLower() + L.T("", " left"); } }
  public string BajoVueltas { get { int t = Tipica(Tiempos); return t == 0 ? "" : Reloj(t) + L.T(" c/u", " each"); } }
  public string BajoRacha { get { double h = PorHora(Rondas, Tiempos); return h < 0 ? "" : h.ToString(h < 10 ? "0.#" : "0") + L.T(" por hora", " per hour"); } }
  public int RachaActual { get { int r = 0; if (Pendiente == 0) for (int i = Rondas.Count - 1; i >= 0 && Rondas[i] == 0; i--) r++; return r; } }
  static string Hoy { get { return DateTime.Now.ToString("yyyy-MM-dd"); } }
  public bool HayProgreso { get { return Rondas.Count > 0 || Pendiente > 0; } }
  void GuardarAnteriores() { try { File.WriteAllText(Ruta("materiales.json"), new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(Anteriores), UTF8); } catch { } }
  void Archivar() {   // el material actual pasa al registro
    if (HayProgreso) Anteriores.Insert(0, new Anterior { Nombre = Material, Foto = Icono, Titulo = TituloP, Desde = Desde == "" ? Hoy : Desde, Hasta = Hoy, Rondas = new List<int>(Rondas), Tiempos = new List<int>(Tiempos), Meta = Meta, Pendiente = Pendiente });
    Rondas.Clear(); Tiempos.Clear(); Pendiente = 0; Desde = ""; Recuperado = 0;
  }
  public void MaterialNuevo(string nombre, string foto, int meta) { Archivar(); Material = nombre; Icono = foto; Meta = meta; GuardarAnteriores(); Guardar(); }
  public void Retomar(Anterior a) {
    Anteriores.Remove(a); Archivar();
    Material = a.Nombre; Icono = a.Foto ?? ""; TituloP = a.Titulo ?? TituloP; Desde = a.Desde ?? ""; Rondas = new List<int>(a.Rondas); Tiempos = Parejo(a.Tiempos, a.Rondas.Count); Meta = a.Meta; Pendiente = a.Pendiente;
    GuardarAnteriores(); Guardar();
  }
  public void Sumar() { if (Desde == "") Desde = Hoy; Pendiente++; }
  public void Terminar(int seg) { if (Desde == "") Desde = Hoy; seg += Recuperado; Recuperado = 0; Rondas.Add(Pendiente); Tiempos.Add(seg < 5 ? 0 : seg); Pendiente = 0; }   // menos de 5 s es una correccion, no una vuelta
  public void Deshacer() {   // quita un material marcado; si no hay, reabre la ultima vuelta
    if (Pendiente > 0) Pendiente--;
    else if (Rondas.Count > 0) { Pendiente = Rondas[Rondas.Count - 1]; Rondas.RemoveAt(Rondas.Count - 1); Recuperado += Tiempos[Tiempos.Count - 1]; Tiempos.RemoveAt(Tiempos.Count - 1); }
  }
  public void Reiniciar() {   // guarda un resumen de la sesion y parte de cero
    if (Rondas.Count > 0) try {
      File.AppendAllText(Ruta("historial.txt"), string.Format("{0:yyyy-MM-dd HH:mm}  {1}  {5}: {2}  {3}: {4}\r\n", DateTime.Now, TituloP, Rondas.Count, Material, Total, Vueltas), UTF8);
    } catch { }
    Archivar(); GuardarAnteriores();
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

// Lo que cambia de un cuadro a otro
class Escena {
  public string Aviso, Bono, Tiempo; public bool TiempoQuieto; public float GolpeMat = 1, GolpeVuelta = 1;
  public bool Espacio, Arriba = true; public string[][] Celdas; public float Abierto; public int Ms;   // Espacio: reserva lugar para el resumen
}

// ---------- Dibujo del panel (lo usan el panel y la vista previa de los ajustes)
class Pintor {
  public const int W = 472, H = 143, EXTRA = 66;   // EXTRA: lugar para el resumen, arriba o abajo
  readonly Datos d;
  readonly Image fondo = Recurso("panel.png"), no = Recurso("ranura-no.png"), si = Recurso("ranura-si.png"), cajon = Recurso("cajon.png");
  float alfa = 1;
  Image icono; string iconoVisto = "";
  public Image Muestra;   // foto que se esta recortando, para la vista previa
  static readonly FontFamily fuente = Familia();
  static readonly Color Crema = Color.FromArgb(229, 200, 138), Suave = Color.FromArgb(188, 168, 128);

  public Pintor(Datos d) { this.d = d; }
  static FontFamily Familia() { try { return new FontFamily("Tahoma"); } catch { return FontFamily.GenericSansSerif; } }
  public static Image Recurso(string n) { using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(n)) return new Bitmap(s); }
  public static Image Vacia() { return Recurso("ranura.png"); }
  public static Image Abrir(string ruta) { using (var m = new MemoryStream(File.ReadAllBytes(ruta))) using (var i = Image.FromStream(m)) return new Bitmap(i); }

  static GraphicsPath Letras(string t, float px, bool negrita) {
    var p = new GraphicsPath();
    var est = negrita && fuente.IsStyleAvailable(FontStyle.Bold) ? FontStyle.Bold : FontStyle.Regular;
    if (!string.IsNullOrEmpty(t)) p.AddString(t, fuente, (int)est, px, PointF.Empty, StringFormat.GenericTypographic);
    return p;
  }
  // texto centrado en (cx, linea base) que se achica si no cabe; devuelve el ancho
  float Texto(Graphics g, string t, float px, float cx, float baseY, float max, Color c, bool negrita = false, bool izquierda = false) {
    using (var p = Letras(t, px, negrita)) {
      if (p.PointCount == 0) return 0;
      var b = p.GetBounds();
      float k = Math.Min(1, max / b.Width), asc = px * fuente.GetCellAscent(FontStyle.Regular) / fuente.GetEmHeight(FontStyle.Regular);
      using (var m = new Matrix()) {
        m.Translate(izquierda ? cx : cx - b.Width * k / 2, baseY); m.Scale(k, k); m.Translate(-b.X, -asc);
        p.Transform(m);
      }
      using (var s1 = new Pen(Color.FromArgb((int)(70 * alfa), 0, 0, 0), 5) { LineJoin = LineJoin.Round }) g.DrawPath(s1, p);
      using (var s2 = new Pen(Color.FromArgb((int)(190 * alfa), 0, 0, 0), 2.2f) { LineJoin = LineJoin.Round }) g.DrawPath(s2, p);
      using (var br = new SolidBrush(Color.FromArgb((int)(255 * alfa), c))) g.FillPath(br, p);
      return b.Width * k;
    }
  }
  static float Ancho(string t, float px) { using (var p = Letras(t, px, false)) return p.PointCount == 0 ? 0 : p.GetBounds().Width; }

  public static float Suave_(float t) { t = Math.Max(0, Math.Min(1, t)); return 1 - (1 - t) * (1 - t) * (1 - t); }
  // el resumen sale de atras del panel; las celdas entran una tras otra
  void Cajon(Graphics g, Escena e) {
    float viaje = 76, x = 16, y = e.Arriba ? 14 - viaje * e.Abierto : H - 14 - 78 + viaje * e.Abierto, borde = e.Arriba ? y + 8 : y + 24;
    var est = g.Save(); g.SetClip(e.Arriba ? new RectangleF(0, -EXTRA, W, EXTRA + 15) : new RectangleF(0, H - 15, W, EXTRA + 15), CombineMode.Intersect);
    g.DrawImage(cajon, x, y, 440, 78);
    for (int i = 0; i < 4; i++) {
      float p = Suave_((e.Ms - 170 - i * 110) / 320f), cx = x + 58 + i * 108, dy = (1 - p) * (e.Arriba ? 9 : -9); if (p <= 0) continue;
      var c = e.Celdas[i]; Color tono = c[3] == "1" ? Color.FromArgb(123, 224, 123) : c[3] == "-1" ? Color.FromArgb(255, 122, 98) : Color.FromArgb(255, 233, 168);
      alfa = p;
      Texto(g, c[0], 11.5f, cx, borde + 10 + dy, 102, Crema); Texto(g, c[1], 24, cx, borde + 32 + dy, 100, tono); Texto(g, c[2], 9.5f, cx, borde + 44 + dy, 102, c[3] == "0" ? Suave : tono);
      if (i > 0) using (var n = new Pen(Color.FromArgb((int)(70 * p), 201, 164, 108), 1)) g.DrawLine(n, cx - 54, borde + 6, cx - 54, borde + 40);
      alfa = 1;
    }
    g.Restore(est);
  }
  // chapa chica sobre el marco: tiempo de la vuelta a la derecha, bono a la izquierda
  void Chapa(Graphics g, float x, string t, bool reloj, Color c) {
    const float y = 5.5f, w = 82, h = 20, r = 6;
    using (var p = new GraphicsPath()) {
      p.AddArc(x, y, r, r, 180, 90); p.AddArc(x + w - r, y, r, r, 270, 90); p.AddArc(x + w - r, y + h - r, r, r, 0, 90); p.AddArc(x, y + h - r, r, r, 90, 90); p.CloseFigure();
      using (var b = new LinearGradientBrush(new RectangleF(x, y - 1, w, h + 2), Color.FromArgb(38, 32, 25), Color.FromArgb(14, 12, 10), 90f)) g.FillPath(b, p);
      using (var n = new Pen(Color.FromArgb(18, 10, 5), 3.4f)) g.DrawPath(n, p);
      using (var n = new Pen(new LinearGradientBrush(new RectangleF(x, y - 1, w, h + 2), Color.FromArgb(224, 178, 118), Color.FromArgb(120, 82, 44), 90f), 1.6f)) g.DrawPath(n, p);
    }
    float a = Ancho(t, 13), ix = x + (w - a - 17) / 2 + 6, iy = y + h / 2;
    using (var n = new Pen(c, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) {
      if (reloj) { g.DrawEllipse(n, ix - 5, iy - 5, 10, 10); g.DrawLine(n, ix, iy, ix, iy - 3); g.DrawLine(n, ix, iy, ix + 2.4f, iy + 1); }
      else { g.DrawLines(n, new[] { new PointF(ix - 4, iy), new PointF(ix, iy - 4.5f), new PointF(ix + 4, iy) }); g.DrawLines(n, new[] { new PointF(ix - 4, iy + 4.5f), new PointF(ix, iy), new PointF(ix + 4, iy + 4.5f) }); }
    }
    Texto(g, t, 13, ix + 11, iy + 4.7f, 60, c, false, true);
  }

  public Bitmap Dibujar(float escala, Escena e = null) {
    e = e ?? new Escena(); string aviso = e.Aviso; float golpeMat = e.GolpeMat, golpeVuelta = e.GolpeVuelta;
    var bmp = new Bitmap(Math.Max(1, (int)Math.Round(W * escala)), Math.Max(1, (int)Math.Round((H + (e.Espacio ? EXTRA : 0)) * escala)), PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(bmp)) {
      g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
      g.ScaleTransform(escala, escala); if (e.Espacio && e.Arriba) g.TranslateTransform(0, EXTRA);
      if (e.Celdas != null && e.Abierto > 0) Cajon(g, e);
      g.DrawImage(fondo, 0, 0, W, H);
      if (e.Bono != null) Chapa(g, 24, e.Bono, false, Color.FromArgb(150, 220, 255));
      if (e.Tiempo != null) Chapa(g, 366, e.Tiempo, true, e.TiempoQuieto ? Color.FromArgb(150, 134, 102) : Color.FromArgb(255, 233, 168));
      Texto(g, aviso ?? d.TituloP, 14, 236, 21, 196, Crema);
      // con foto: foto, material, vueltas y racha. Sin foto: material al centro
      if (d.Icono != iconoVisto) { iconoVisto = d.Icono; icono = null; try { if (d.Icono != "") icono = Abrir(d.Ruta(d.Icono)); } catch { } }
      Image foto = Muestra ?? icono; bool f = foto != null;
      float xm = f ? 150 : 236, xv = f ? 282 : 86, xr = f ? 396 : 386, wm = f ? 136 : 154, wo = f ? 108 : 134;
      if (f) Foto(g, foto, 19, 32, 55);
      Texto(g, d.Vueltas, 12, xv, 43, wo, Crema);
      Texto(g, d.Material, 12, xm, 43, wm, Crema);
      Texto(g, d.Racha, 12, xr, 43, wo, Crema);
      string bm = d.BajoMaterial, bv = d.BajoVueltas, br = d.BajoRacha; bool bajo = bm + bv + br != "";   // con la linea chica, los numeros suben un poco
      float yn = bajo ? 70 : 77, tn = bajo ? 26 : 32;
      Texto(g, d.Rondas.Count.ToString(), tn, xv, yn, wo, Crema);
      Texto(g, bm, 10, xm, 83, wm, d.Faltan == 0 ? Color.FromArgb(123, 224, 123) : Suave); Texto(g, bv, 10, xv, 83, wo, Suave); Texto(g, br, 10, xr, 83, wo, Suave);
      if (d.Meta > 0) {   // barra de la meta, al pie de los numeros
        float x0 = 15.5f, an = 441; using (var n = new SolidBrush(Color.FromArgb(200, 8, 6, 4))) g.FillRectangle(n, x0, 86.2f, an, 3.6f);
        float p = Math.Min(1, (d.Total + d.Pendiente) / (float)d.Meta); if (p > 0) using (var c = new LinearGradientBrush(new RectangleF(x0, 86, an, 4), Color.FromArgb(150, 104, 44), p >= 1 ? Color.FromArgb(110, 214, 110) : Color.FromArgb(255, 214, 120), 0f)) g.FillRectangle(c, x0, 86.2f, an * p, 3.6f);
      }
      int r = d.RachaActual;
      Texto(g, r.ToString(), tn, xr, yn, wo, r >= 5 ? Color.FromArgb(255, 122, 98) : Crema);
      Centro(g, golpeMat, xm, wm, bajo);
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
  // la foto, dentro de una ranura con marco de bronce
  public static void Foto(Graphics g, Image foto, float x, float y, float l) {
    float e = Math.Min(l / foto.Width, l / foto.Height), w = foto.Width * e, h = foto.Height * e;
    using (var fondo = new SolidBrush(Color.FromArgb(20, 17, 12))) g.FillRectangle(fondo, x, y, l, l);
    var est = g.Save(); g.SetClip(new RectangleF(x, y, l, l), CombineMode.Intersect);
    g.DrawImage(foto, x + (l - w) / 2, y + (l - h) / 2, w, h); g.Restore(est);
    using (var p = new Pen(Color.FromArgb(18, 10, 5), 3.4f)) g.DrawRectangle(p, x, y, l, l);
    using (var p = new Pen(Color.FromArgb(176, 134, 80), 1.6f)) g.DrawRectangle(p, x, y, l, l);
    using (var p = new Pen(Color.FromArgb(120, 0, 0, 0), 1)) g.DrawRectangle(p, x + 1.5f, y + 1.5f, l - 3, l - 3);
  }
  void Centro(Graphics g, float z, float cx, float max, bool bajo) {
    string t = d.Total.ToString(), de = d.Meta > 0 ? "/" + d.Meta : "", mas = d.Pendiente > 0 ? "+" + d.Pendiente : ""; float px = bajo ? 29 : 36, y = bajo ? 9.5f : 12.5f;
    float a = Ancho(t, px), m = de == "" ? 0 : Ancho(de, 15) + 3, b = mas == "" ? 0 : Ancho(mas, 18) + 7, total = a + m + b, k = Math.Min(1, max / total) * z;
    var est = g.Save();
    g.TranslateTransform(cx, bajo ? 61 : 66); g.ScaleTransform(k, k); g.TranslateTransform(-total / 2, 0);
    Texto(g, t, px, 0, y, 999, Color.FromArgb(255, 233, 168), false, true);
    if (de != "") Texto(g, de, 15, a + 3, y, 999, Suave, false, true);
    if (mas != "") Texto(g, mas, 18, a + m + 7, y - 3, 999, Color.FromArgb(123, 224, 123), false, true);
    g.Restore(est);
  }
}

// ---------- El panel que va encima del juego
class Panel_ : Form {
  readonly Datos d; readonly Pintor pintor;
  public bool Moviendo; public string Cuenta; string aviso; int avisoHasta;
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
  // donde va el panel (sin contar el lugar del resumen, que se reserva hacia el lado elegido)
  Point Lugar(Size s) {
    var b = Screen.PrimaryScreen.Bounds; double x = d.X * b.Width, y = d.Y * b.Height;
    if (d.X >= 0 && d.X < 1) x = Math.Max(0, Math.Min(x, b.Width - s.Width));     // que no se salga de la pantalla
    if (d.Y >= 0 && d.Y < 1) y = Math.Max(0, Math.Min(y, b.Height - s.Height));
    return new Point((int)Math.Round(x), (int)Math.Round(y));
  }
  int Px(int v) { return (int)Math.Round(v * Escala); }
  bool Direccion(int y) {   // si hacia el lado elegido no cabe, va hacia el otro
    int alto = Screen.PrimaryScreen.Bounds.Height, ex = Px(Pintor.EXTRA), h = Px(Pintor.H); if (y < 0 || y >= alto) return d.HaciaArriba;
    return d.HaciaArriba ? y - ex >= 0 || y + h + ex > alto : y + h + ex > alto && y - ex >= 0;
  }
  public Rectangle Cuerpo { get { return new Rectangle(Left, Top + (espacio && arriba ? Px(Pintor.EXTRA) : 0), Width, Px(Pintor.H)); } }
  bool espacio, arriba = true; string[][] celdas; int tCajon; public bool TiempoQuieto; public string Tiempo;
  const int ABRE = 460, CIERRA = 380;
  public void Resumir(string[][] c) { celdas = c; tCajon = Environment.TickCount; Pintar(); }
  public void Recoger() { if (celdas != null) { int fin = tCajon + ABRE + d.ResumenSeg * 1000; if (Environment.TickCount - fin < 0) tCajon = Environment.TickCount - ABRE - d.ResumenSeg * 1000; } }
  float Abierto(int ms) { int fin = ABRE + d.ResumenSeg * 1000; return ms < ABRE ? Pintor.Suave_(ms / (float)ABRE) : ms < fin ? 1 : 1 - Pintor.Suave_((ms - fin) / (float)CIERRA); }
  static float Golpe(int desde, float tam) { float t = (Environment.TickCount - desde) / (float)DURA; return t < 0 || t >= 1 ? 1 : 1 + (tam - 1) * (1 - t) * (1 - t); }
  public void Animar(bool vuelta) { if (vuelta) tVuelta = Environment.TickCount; else tMat = Environment.TickCount; }
  public void Avisar(string t, int ms = 1600) { aviso = t; avisoHasta = Environment.TickCount + ms; Pintar(); }
  public void Tic() {
    int a = Environment.TickCount;
    if (aviso != null && !Moviendo && a - avisoHasta > 0) { aviso = null; Pintar(); }
    else if (celdas != null && (a - tCajon < 1100 || a - tCajon > ABRE + d.ResumenSeg * 1000)) { if (a - tCajon > ABRE + d.ResumenSeg * 1000 + CIERRA) celdas = null; Pintar(); }
    else if (a - tMat < DURA + 60 || a - tVuelta < DURA + 60) Pintar();
    else if (Screen.PrimaryScreen.Bounds.Size != pantalla) Pintar();
  }
  public void Pintar() {
    if (!Win.Es || !IsHandleCreated) return;
    pantalla = Screen.PrimaryScreen.Bounds.Size;
    var cuerpo = Lugar(new Size(Px(Pintor.W), Px(Pintor.H)));
    if (!Moviendo) { espacio = d.VerResumen || celdas != null; arriba = Direccion(cuerpo.Y); }
    int ms = Environment.TickCount - tCajon;
    var es = new Escena { Aviso = Moviendo ? L.T("Arrástrame", "Drag me") : aviso, GolpeMat = Golpe(tMat, 1.45f), GolpeVuelta = Golpe(tVuelta, 1.8f), Bono = Cuenta, Tiempo = d.VerTiempo ? Tiempo : null, TiempoQuieto = TiempoQuieto,
      Espacio = espacio, Arriba = arriba, Celdas = celdas, Ms = ms, Abierto = celdas == null ? 0 : Abierto(ms) };
    using (var b = pintor.Dibujar(Escala, es)) {
      IntPtr dc = Win.GetDC(IntPtr.Zero), mem = Win.CreateCompatibleDC(dc), h = b.GetHbitmap(Color.FromArgb(0)), viejo = Win.SelectObject(mem, h);
      try {
        var l = Moviendo ? Location : new Point(cuerpo.X, cuerpo.Y - (espacio && arriba ? Px(Pintor.EXTRA) : 0));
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
        var b = Screen.PrimaryScreen.Bounds; d.X = Left / (double)b.Width; d.Y = Cuerpo.Top / (double)b.Height; d.Guardar(); return;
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

// ---------- Avisos: fin de un bono, cierre de un evento y reinicio diario
class Avisos {
  readonly Datos d; DateTime bono = DateTime.MinValue, antes = DateTime.Now; bool avisado;
  public Avisos(Datos d) { this.d = d; }
  public bool Corriendo { get { return bono != DateTime.MinValue; } }
  public void Alternar(DateTime ahora) { bono = Corriendo ? DateTime.MinValue : ahora.AddMinutes(d.BonoMin); avisado = false; }
  public string Cuenta(DateTime ahora) { return Corriendo ? Datos.Reloj(Math.Max(0, (int)Math.Ceiling((bono - ahora).TotalSeconds))) : null; }
  public long FinBono { get { return Corriendo ? (long)(bono.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds : 0; } }
  // medianoche de Europa central en la hora de este PC: a esa hora reinicia lo diario del juego
  public static string HoraDiaria() {
    try { var z = TimeZoneInfo.FindSystemTimeZoneById("Central European Standard Time"); var m = TimeZoneInfo.ConvertTime(DateTime.UtcNow, TimeZoneInfo.Utc, z).Date.AddDays(1); return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(m, DateTimeKind.Unspecified), z).ToLocalTime().ToString("HH:mm"); } catch { return "00:00"; }
  }
  // lo que hay que avisar desde la ultima revision
  public List<string> Revisar(DateTime ahora) {
    var l = new List<string>(); DateTime a = antes; antes = ahora;
    if ((ahora - a).TotalMinutes > 10) a = ahora.AddSeconds(-5);   // el PC estuvo suspendido: no soltar avisos viejos
    Func<DateTime, bool> paso = t => a < t && t <= ahora;
    if (Corriendo) {
      if (!avisado && d.BonoMin > 1 && ahora >= bono.AddMinutes(-1)) { avisado = true; l.Add(d.BonoNombre + L.T(": queda 1 minuto", ": 1 minute left")); }
      if (ahora >= bono) { bono = DateTime.MinValue; l.Add(d.BonoNombre + L.T(": se terminó", ": it's over")); }
    }
    if (d.Evento != DateTime.MinValue) {
      string n = d.EventoNombre == "" ? L.T("Evento", "Event") : d.EventoNombre;
      if (paso(d.Evento.AddHours(-24))) l.Add(n + L.T(": queda 1 día", ": 1 day left")); if (paso(d.Evento.AddHours(-1))) l.Add(n + L.T(": queda 1 hora", ": 1 hour left"));
      if (paso(d.Evento.AddMinutes(-10))) l.Add(n + L.T(": quedan 10 minutos", ": 10 minutes left")); if (paso(d.Evento)) l.Add(n + L.T(": terminó", ": it has ended"));
    }
    TimeSpan h; if (d.Diario && TimeSpan.TryParse(d.DiarioHora, out h)) foreach (int dia in new[] { 0, 1 }) {
      var t = ahora.Date.AddDays(dia) + h;
      if (paso(t.AddMinutes(-15))) l.Add(L.T("Reinicio diario en 15 minutos", "Daily reset in 15 minutes")); if (paso(t)) l.Add(L.T("Reinicio diario", "Daily reset"));
    }
    return l;
  }
  static byte[] campana;
  public static void Sonar() {   // dos notas suaves, generadas aqui
    try {
      if (campana == null) using (var m = new MemoryStream()) using (var w = new BinaryWriter(m)) {
        const int R = 22050, N = R * 9 / 10; w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + N * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(R); w.Write(R * 2); w.Write((short)2); w.Write((short)16); w.Write(Encoding.ASCII.GetBytes("data")); w.Write(N * 2);
        for (int i = 0; i < N; i++) { double t = i / (double)R, v = 0; foreach (var q in new[] { new[] { 0, 659.3 }, new[] { .18, 987.8 } }) if (t >= q[0]) { double u = t - q[0]; v += Math.Sin(2 * Math.PI * q[1] * u) * Math.Exp(-5 * u) * Math.Min(1, u * 200); } w.Write((short)(v * 7000)); }
        campana = m.ToArray();
      }
      new System.Media.SoundPlayer(new MemoryStream(campana)).Play();
    } catch { }
  }
}

// ---------- Ventana de ajustes (y bienvenida la primera vez)
class Ajustes : Form {
  readonly Datos d; readonly Pintor pintor; readonly App app;
  readonly Button[] bTecla = new Button[4]; Label nota; Control caja; static int pestana; readonly List<Panel> paginas = new List<Panel>(); readonly List<Button> solapas = new List<Button>(); TextBox cajaMeta; Button bBono; readonly PictureBox vista = new PictureBox();
  Button bMover, bRegistro; TextBox cajaMaterial; int capturando = -1; bool soltar; readonly float k; int y;
  static readonly Color Fondo = Color.FromArgb(28, 24, 18), Crema = Color.FromArgb(229, 200, 138), Claro = Color.FromArgb(255, 233, 168);

  int S(int v) { return (int)Math.Round(v * k); }
  public Ajustes(Datos d, Pintor p, App app, bool primera) {
    this.d = d; pintor = p; this.app = app;
    using (var g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
    Text = primera ? L.T("Bienvenido a DSO Counter", "Welcome to DSO Counter") : L.T("Ajustes de DSO Counter", "DSO Counter settings");
    AutoScaleMode = AutoScaleMode.None; Font = new Font("Tahoma", S(13), GraphicsUnit.Pixel);
    BackColor = Fondo; ForeColor = Crema; FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; TopMost = true;
    StartPosition = FormStartPosition.CenterScreen; Icon = App.Icono; DoubleBuffered = true;
    caja = this; y = S(12);
    vista.SetBounds(S(20), y, S(472), S(143)); vista.BackColor = Fondo; Controls.Add(vista); y += S(150);
    if (!primera && app.Act != null && app.Act.Nueva != null) {
      var u = Boton(L.T("Hay una versión nueva (", "New version available (") + app.Act.Texto + L.T("): actualizar", "): update"), app.Actualizar); u.SetBounds(S(20), y, S(472), S(34)); u.BackColor = Color.FromArgb(40, 88, 44); Controls.Add(u); y += S(40);
    }
    if (primera) {
      Parrafo(L.T("Cuenta tus vueltas y los materiales que te dropean. Elige cómo vas a contar y listo: el panel aparece solo al entrar al juego.", "Count your runs and the materials you get. Choose how you want to count and you're set: the panel shows up when you enter the game."));
      y += S(4);
    }
    int arriba = y, fondo = 0;
    if (!primera) {
      string[] t = { L.T("Material", "Material"), L.T("Vuelta", "Run"), L.T("Controles", "Controls"), L.T("Avisos", "Alerts"), "Panel" };
      for (int i = 0; i < 5; i++) { int n = i; var b = Boton(t[i], () => Ver(n)); b.SetBounds(S(20 + i * 95), y, S(92), S(32)); Controls.Add(b); solapas.Add(b); }
      arriba = y + S(38);
    }
    Pagina(arriba);
    if (primera) Controles(true);
    Material_(primera); fondo = Math.Max(fondo, y);
    if (!primera) {
      Pagina(arriba); Vuelta_(); fondo = Math.Max(fondo, y);
      Pagina(arriba); Controles(false); fondo = Math.Max(fondo, y);
      Pagina(arriba); Avisos_(); fondo = Math.Max(fondo, y);
      Pagina(arriba); Panel_1(); fondo = Math.Max(fondo, y);
    }
    foreach (var p1 in paginas) p1.Height = fondo;
    caja = this; y = arriba + fondo + S(6); if (!primera) Ver(pestana);
    var ok = Boton(primera ? L.T("Empezar", "Start") : L.T("Listo", "Done"), Close); ok.SetBounds(S(20), y, S(472), S(38)); ok.Font = new Font(Font, FontStyle.Bold); ok.BackColor = Color.FromArgb(96, 70, 34); Controls.Add(ok); y += S(44);
    Parrafo(L.T("Para volver aquí: icono +1 junto al reloj, o Ctrl+Shift+E dentro del juego.  v", "To come back here: +1 icon by the clock, or Ctrl+Shift+E in game.  v") + Actualizador.Actual.ToString(3));
    int alto = y + S(6), max = Screen.PrimaryScreen.WorkingArea.Height - S(50);
    if (alto > max) { AutoScroll = true; ClientSize = new Size(S(512) + SystemInformation.VerticalScrollBarWidth, max); }   // pantallas chicas
    else ClientSize = new Size(S(512), alto);
    PintarVista();
  }
  void Pagina(int arriba) { var p = new Panel { Bounds = new Rectangle(0, arriba, S(512), S(10)), BackColor = Fondo }; Controls.Add(p); paginas.Add(p); caja = p; y = 0; }
  public void Ver(int n) {
    pestana = n; for (int i = 0; i < paginas.Count; i++) { paginas[i].Visible = i == n; solapas[i].BackColor = i == n ? Color.FromArgb(110, 80, 38) : Color.FromArgb(40, 32, 21); }
  }
  void Controles(bool primera) {
    if (primera) Titulo_(L.T("Controles", "Controls"));
    Fila2(Boton(L.T("Mi mouse tiene botones laterales", "My mouse has side buttons"), () => Preset(6, 5, 0)), Boton(L.T("Solo teclado (F8 y F7)", "Keyboard only (F8 and F7)"), () => Preset(119, 118, 0)));
    string[] ac = { L.T("Sumar un material", "Add a material"), L.T("Deshacer / tiempo a 0", "Undo / reset time"), L.T("Terminar la vuelta", "Finish the run"), L.T("Iniciar o parar el bono", "Start or stop the buff") };
    for (int i = 0; i < (primera ? 3 : 4); i++) { int n = i; bTecla[i] = Boton("", () => Capturar(n)); Fila(ac[i], bTecla[i]); }
    nota = Parrafo("", 3); PintarTeclas();
  }
  void Material_(bool primera) {
    if (primera) Titulo_(L.T("Qué cuentas", "What you count"));
    cajaMaterial = Campo(L.T("Nombre del material", "Material name"), d.Material, t => d.Material = t);
    var ic = new Panel { Size = new Size(S(290), S(30)) };
    var b1 = Boton(L.T("Subir foto...", "Upload photo..."), () => app.CambiarFoto(this)); b1.SetBounds(0, 0, S(200), S(30));
    var b2 = Boton(L.T("Quitar", "Remove"), () => { d.Icono = ""; Cambio(); }); b2.SetBounds(S(208), 0, S(82), S(30));
    ic.Controls.Add(b1); ic.Controls.Add(b2); Fila(L.T("Foto del material", "Material photo"), ic);
    cajaMeta = Campo(L.T("Meta (vacío: sin meta)", "Goal (empty: no goal)"), d.Meta == 0 ? "" : d.Meta.ToString(), t => { int n; d.Meta = int.TryParse(t, out n) ? n : 0; }); SoloNumeros(cajaMeta, 6);
    Campo(L.T("Título (mapa, jefe...)", "Title (map, boss...)"), d.TituloP, t => d.TituloP = t);
    if (primera) return;
    Campo(L.T("Nombre de las vueltas", "Name for runs"), d.Vueltas, t => d.Vueltas = t); Campo(L.T("Nombre de la racha", "Name for the dry streak"), d.Racha, t => d.Racha = t);
    bRegistro = Boton("", () => app.VerRegistro(this)); Fila(L.T("Farmeos anteriores", "Previous farming"), bRegistro); PintarRegistro();
    Fila("", Boton(L.T("Partir de cero", "Start over"), app.ConfirmarCero));
  }
  void Vuelta_() {
    Titulo_(L.T("Tiempo de la vuelta", "Run time"));
    Marca(L.T("Mostrar el tiempo en el panel", "Show the time on the panel"), d.VerTiempo, v => { d.VerTiempo = v; Cambio(); });
    Numero(L.T("Espera antes de contar", "Wait before counting"), d.Espera, 0, 3, n => d.Espera = n);
    Parrafo(L.T("Segundos desde que terminas una vuelta hasta que empieza a correr la siguiente, por el cambio de mapa.", "Seconds from finishing a run until the next one starts counting, to allow for the map change."));
    Fila("", Boton(L.T("Volver el tiempo a 0", "Reset the time to 0"), app.TiempoCero));
    Titulo_(L.T("Resumen al terminar la vuelta", "Summary when a run ends"));
    Marca(L.T("Desplegar el resumen", "Show the summary"), d.VerResumen, v => { d.VerResumen = v; Cambio(); });
    Hacia(L.T("En el juego se abre", "In game it opens"), d.HaciaArriba, v => d.HaciaArriba = v);
    Hacia(L.T("En OBS se abre", "In OBS it opens"), d.ArribaOBS, v => d.ArribaOBS = v);
    Numero(L.T("Segundos a la vista", "Seconds on screen"), d.ResumenSeg, 2, 2, n => d.ResumenSeg = n);
    Numero(L.T("Vueltas del promedio", "Runs in the average"), d.Ultimas, 1, 2, n => d.Ultimas = n);
    Fila("", Boton(L.T("Ver un ejemplo en el panel", "Show an example on the panel"), () => app.Panel.Resumir(Datos.ResumenEjemplo())));
  }
  void Hacia(string t, bool arriba, Action<bool> poner) {
    var l = Lista(); l.Items.Add(L.T("Hacia arriba", "Upwards")); l.Items.Add(L.T("Hacia abajo", "Downwards")); l.SelectedIndex = arriba ? 0 : 1;
    l.SelectedIndexChanged += (o, e) => { poner(l.SelectedIndex == 0); Cambio(); }; Fila(t, l);
  }
  void Numero(string t, int v, int min, int cifras, Action<int> poner) { SoloNumeros(Campo(t, v.ToString(), x => { int n; if (int.TryParse(x, out n) && n >= min) poner(n); }), cifras); }
  void Avisos_() {
    Titulo_(L.T("Bono (elixir, comida, pergamino...)", "Buff (elixir, food, scroll...)"));
    Campo(L.T("Nombre", "Name"), d.BonoNombre, t => d.BonoNombre = t);
    SoloNumeros(Campo(L.T("Duración en minutos", "Length in minutes"), d.BonoMin.ToString(), t => { int n; d.BonoMin = int.TryParse(t, out n) && n > 0 ? n : 30; }), 3);
    bBono = Boton("", () => { app.AlternarBono(); }); Fila("", bBono); PintarBono();
    Titulo_(L.T("Cierre del evento", "Event ending"));
    Campo(L.T("Nombre", "Name"), d.EventoNombre, t => d.EventoNombre = t);
    var f = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd-MM-yyyy   HH:mm", ShowCheckBox = true, Size = new Size(S(290), S(26)), Value = d.Evento == DateTime.MinValue ? DateTime.Today.AddDays(7).AddHours(20) : d.Evento };
    f.Checked = d.Evento != DateTime.MinValue; f.ValueChanged += (o, e) => { d.Evento = f.Checked ? new DateTime(f.Value.Year, f.Value.Month, f.Value.Day, f.Value.Hour, f.Value.Minute, 0) : DateTime.MinValue; d.Guardar(); };
    Fila(L.T("Termina (hora de tu PC)", "Ends (your PC's time)"), f);
    Parrafo(L.T("Avisa 1 día, 1 hora y 10 minutos antes.", "Alerts 1 day, 1 hour and 10 minutes before."));
    Titulo_(L.T("Otros", "Other"));
    var hora = Campo(L.T("Hora del reinicio diario", "Daily reset time"), d.DiarioHora == "" ? d.DiarioHora = Avisos.HoraDiaria() : d.DiarioHora, t => { TimeSpan h; if (Regex.IsMatch(t, @"^\d{1,2}:\d\d$") && TimeSpan.TryParse(t, out h)) d.DiarioHora = t; }); hora.MaxLength = 5;
    Marca(L.T("Avisar el reinicio diario", "Alert me about the daily reset"), d.Diario, v => { d.Diario = v; d.Guardar(); });
    Marca(L.T("Avisar con sonido", "Play a sound"), d.Sonido, v => { d.Sonido = v; d.Guardar(); if (v) Avisos.Sonar(); });
  }
  void Panel_1() {
    var idi = Lista(); idi.Items.Add("Español"); idi.Items.Add("English"); idi.SelectedIndex = L.Ingles ? 1 : 0;
    idi.SelectedIndexChanged += (o, e) => { string i = idi.SelectedIndex == 1 ? "en" : "es"; BeginInvoke((Action)(() => app.CambiarIdioma(i))); };
    Fila(L.T("Idioma", "Language"), idi);
    var tam = new TrackBar { Minimum = 12, Maximum = 32, Value = Math.Max(12, Math.Min(32, (int)Math.Round(d.Tamano * 20))), TickStyle = TickStyle.None, AutoSize = false, Size = new Size(S(290), S(28)), BackColor = Fondo };
    tam.ValueChanged += (o, e) => { d.Tamano = tam.Value / 20.0; Cambio(); }; Fila(L.T("Tamaño", "Size"), tam);
    var juego = Lista(); LlenarJuegos(juego); Fila(L.T("Contar dentro de", "Count inside"), juego);
    Marca(L.T("Los clics atraviesan el panel y llegan al juego", "Clicks go through the panel to the game"), d.Atravesar, v => { d.Atravesar = v; app.Panel.Estilo(); d.Guardar(); });
    bMover = Boton(L.T("Mover panel", "Move panel"), () => app.Mover());
    Fila2(bMover, Boton(L.T("Volver a su lugar", "Reset position"), () => { d.X = 0.7; d.Y = 0.8667; Cambio(); }));
    var obs = Boton(L.T("Copiar enlace para OBS", "Copy OBS link"), CopiarOBS); obs.SetBounds(S(20), y, S(472), S(30)); caja.Controls.Add(obs); y += S(36);
  }
  void Marca(string t, bool v, Action<bool> poner) {
    var c = new CheckBox { Text = t, Checked = v, AutoSize = true, Location = new Point(S(20), y + S(2)) }; c.CheckedChanged += (o, e) => poner(c.Checked); caja.Controls.Add(c); y += S(28);
  }
  static void SoloNumeros(TextBox t, int max) { t.MaxLength = max; t.KeyPress += (o, e) => { if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true; }; }
  public void PintarBono() { if (bBono != null) { string c = app.Av == null ? null : app.Av.Cuenta(DateTime.Now); string t = c == null ? L.T("Iniciar ahora", "Start now") : L.T("Parar  (", "Stop  (") + c + ")"; if (bBono.Text != t) bBono.Text = t; } }
  void Titulo_(string t) { y += S(6); caja.Controls.Add(new Label { Text = t, AutoSize = true, ForeColor = Claro, Font = new Font("Tahoma", S(16), GraphicsUnit.Pixel), Location = new Point(S(18), y) }); y += S(27); }
  Label Parrafo(string t, int lineas = 0) {
    int h = lineas > 0 ? S(17) * lineas : TextRenderer.MeasureText(t, Font, new Size(S(472), 999), TextFormatFlags.WordBreak).Height + S(2);
    var l = new Label { Text = t, ForeColor = Color.FromArgb(180, 158, 112), Bounds = new Rectangle(S(18), y, S(476), h) }; caja.Controls.Add(l); y += h + S(2); return l;
  }
  Button Boton(string t, Action a) {
    var b = new BotonB { Text = t, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(58, 44, 26), ForeColor = Color.FromArgb(246, 227, 180), Size = new Size(S(290), S(30)), Cursor = Cursors.Hand, UseVisualStyleBackColor = false };
    b.FlatAppearance.BorderColor = Color.FromArgb(168, 131, 74); b.FlatAppearance.MouseOverBackColor = Color.FromArgb(90, 68, 39);
    b.Click += (o, e) => a(); return b;
  }
  class BotonB : Button { public BotonB() { SetStyle(ControlStyles.Selectable, false); } }   // sin foco: el teclado no los activa mientras se elige una tecla
  void Fila(string t, Control c) {
    if (t != "") caja.Controls.Add(new Label { Text = t, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, Bounds = new Rectangle(S(18), y, S(180), S(30)) });
    c.Location = new Point(S(202), y + (S(30) - c.Height) / 2); caja.Controls.Add(c); y += S(35);
  }
  ComboBox Lista() { return new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(14, 12, 9), ForeColor = Claro, Size = new Size(S(290), S(28)) }; }
  void Fila2(Control a, Control b) { a.SetBounds(S(20), y, S(232), S(30)); b.SetBounds(S(260), y, S(232), S(30)); caja.Controls.Add(a); caja.Controls.Add(b); y += S(36); }
  TextBox Campo(string t, string v, Action<string> poner) {
    var x = new TextBox { Text = v, MaxLength = 28, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.FromArgb(14, 12, 9), ForeColor = Claro, Width = S(290) };
    x.TextChanged += (o, e) => { poner(x.Text); Cambio(); }; Fila(t, x); return x;
  }
  void Cambio() { d.Guardar(); app.Panel.Pintar(); PintarVista(); }
  public void PintarVista() {
    float e = k; var viejo = vista.Image; var demo = pintor.Dibujar(e, new Escena { Bono = app.Panel.Cuenta, Tiempo = d.VerTiempo ? app.Panel.Tiempo ?? "0:00" : null, TiempoQuieto = app.Panel.TiempoQuieto }); vista.Image = demo; if (viejo != null) viejo.Dispose();
  }
  void Preset(int sumar, int des, int vuelta) { capturando = -1; d.TSumar = sumar; d.TDeshacer = des; d.TVuelta = vuelta; PintarTeclas(); d.Guardar(); }
  void PintarTeclas() {
    int[] t = { d.TSumar, d.TDeshacer, d.TVuelta };
    for (int i = 0; i < 3; i++) bTecla[i].Text = Datos.Nombre(t[i]);
    if (bTecla[3] != null) bTecla[3].Text = d.TBono == 0 ? L.T("Sin tecla", "No key") : Datos.Nombre(d.TBono);
    bool chat = t.Any(Datos.SeEscribe) || Datos.SeEscribe(d.TBono);
    nota.Text = chat ? L.T("Ojo: esa tecla también contará cuando escribas en el chat del juego. Una como F8 es más segura.", "Careful: that key will also count when you type in the game chat. One like F8 is safer.")
      : L.T("Haz clic en un control y aprieta la tecla o botón que quieras. En \"Terminar la vuelta\", Esc vuelve a mantener la de sumar. Mantener la de deshacer deja el tiempo en 0.", "Click a control and press the key or button you want. In \"Finish the run\", Esc goes back to holding the add key. Holding the undo key resets the time to 0.");
    nota.ForeColor = chat ? Color.FromArgb(255, 150, 110) : Color.FromArgb(180, 158, 112);
  }
  void Capturar(int n) { PintarTeclas(); capturando = n; soltar = true; ActiveControl = null; bTecla[n].Text = L.T("Aprieta una tecla o botón...", "Press a key or button..."); }
  public bool Capturando { get { return capturando >= 0; } }
  public void TicCaptura() {
    int t = Win.Tecla();
    if (soltar) { if (t == 0) soltar = false; return; }
    if (t == 0) return;
    if (capturando == 3) d.TBono = t == 27 || t == d.TSumar || t == d.TDeshacer || t == d.TVuelta ? 0 : t;
    else if (t != 27) { d.Asignar(capturando, t); if (t == d.TBono) d.TBono = 0; } else if (capturando == 2) d.Asignar(2, 0);
    capturando = -1; PintarTeclas(); d.Guardar();
  }
  protected override bool ProcessCmdKey(ref Message m, Keys t) { return Capturando || base.ProcessCmdKey(ref m, t); }
  public void PintarMover() { if (bMover != null) bMover.Text = app.Panel.Moviendo ? L.T("Fijar aquí", "Lock here") : L.T("Mover panel", "Move panel"); }
  void PintarRegistro() { if (bRegistro != null) bRegistro.Text = L.T("Ver registro (", "View log (") + d.Anteriores.Count + ")"; }
  public void Recargar() { if (cajaMaterial.Text != d.Material) cajaMaterial.Text = d.Material; string m = d.Meta == 0 ? "" : d.Meta.ToString(); if (cajaMeta.Text != m) cajaMeta.Text = m; PintarRegistro(); PintarVista(); }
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
    MessageBox.Show(this, L.T("Enlace copiado. En OBS agrega una fuente \"Navegador\", pégalo en URL y usa ancho 472 y alto 209.\n\nCon alto 143 se ve igual, pero sin el resumen de cada vuelta.", "Link copied. In OBS add a \"Browser\" source, paste it in URL and set width 472 and height 209.\n\nWith height 143 it looks the same, but without the run summary."), "OBS");
  }
}

// ---------- Base de las ventanas chicas: colores, escala y botones
class Ventana : Form {
  protected readonly float k; protected static readonly Color Claro = Color.FromArgb(255, 233, 168), Tenue = Color.FromArgb(180, 158, 112);
  protected int S(float v) { return (int)Math.Round(v * k); }
  protected Ventana(string titulo, int w, int h) {
    using (var g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
    Text = titulo; Icon = App.Icono; AutoScaleMode = AutoScaleMode.None; Font = new Font("Tahoma", S(13), GraphicsUnit.Pixel);
    BackColor = Color.FromArgb(28, 24, 18); ForeColor = Color.FromArgb(229, 200, 138); FormBorderStyle = FormBorderStyle.FixedDialog;
    MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.CenterScreen; ClientSize = new Size(S(w), S(h));
  }
  protected Button Boton(string t, int x, int y, int w, int h, Action a, bool fuerte = false) {
    var b = new Button { Text = t, FlatStyle = FlatStyle.Flat, BackColor = fuerte ? Color.FromArgb(96, 70, 34) : Color.FromArgb(58, 44, 26), ForeColor = Color.FromArgb(246, 227, 180), Bounds = new Rectangle(S(x), S(y), S(w), S(h)), Cursor = Cursors.Hand };
    if (fuerte) b.Font = new Font(Font, FontStyle.Bold);
    b.FlatAppearance.BorderColor = Color.FromArgb(168, 131, 74); b.FlatAppearance.MouseOverBackColor = Color.FromArgb(90, 68, 39);
    b.Click += (o, e) => a(); Controls.Add(b); return b;
  }
  protected Label Texto(string t, int x, int y, int w, int h, Color c, int px = 13, ContentAlignment al = ContentAlignment.TopLeft) {
    var l = new Label { Text = t, Bounds = new Rectangle(S(x), S(y), S(w), S(h)), ForeColor = c, TextAlign = al, UseMnemonic = false }; if (px != 13) l.Font = new Font("Tahoma", S(px), GraphicsUnit.Pixel); Controls.Add(l); return l;
  }
  protected PictureBox Marco(Image foto, int x, int y, int l) {
    int n = S(l + 6); var b = new Bitmap(n, n);
    using (var g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.SmoothingMode = SmoothingMode.AntiAlias; g.ScaleTransform(k, k);
      if (foto != null) Pintor.Foto(g, foto, 3, 3, l); else using (var v = Pintor.Vacia()) g.DrawImage(v, 2, 2, l + 2, l + 2); }
    var p = new PictureBox { Image = b, Bounds = new Rectangle(S(x), S(y), n, n) }; Controls.Add(p); return p;
  }
  protected static Image AbrirFoto(Datos d, string n) { try { return string.IsNullOrEmpty(n) ? null : Pintor.Abrir(d.Ruta(n)); } catch { return null; } }
}

// ---------- Subir y recortar la foto, con vista previa del panel
class Recortar : Ventana {
  readonly Pintor pintor; readonly PictureBox vista = new PictureBox(); readonly Lienzo lienzo; readonly Button usar, otra; readonly Label ayuda;
  public Bitmap Resultado;
  public Recortar(Datos d, Pintor p) : base(L.T("Foto del material", "Material photo"), 512, 612) {
    pintor = p;
    Texto(L.T("Así se verá:", "This is how it will look:"), 18, 10, 300, 18, Claro);
    vista.Bounds = new Rectangle(S(20), S(32), S(472), S(143)); Controls.Add(vista);
    lienzo = new Lienzo(k) { Bounds = new Rectangle(S(20), S(188), S(472), S(330)) }; Controls.Add(lienzo);
    lienzo.Cambio += Previa; lienzo.Pedir += Elegir;
    ayuda = Texto("", 18, 524, 476, 34, Tenue);
    otra = Boton(L.T("Otra imagen...", "Another image..."), 20, 564, 150, 36, Elegir);
    usar = Boton(L.T("Usar esta foto", "Use this photo"), 290, 564, 202, 36, Aceptar, true);
    AllowDrop = true; KeyPreview = true;
    DragEnter += (o, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
    DragDrop += (o, e) => { var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null && f.Length > 0) Cargar(f[0]); };
    KeyDown += (o, e) => { if (e.Control && e.KeyCode == Keys.V) Pegar(); };
    Previa();
  }
  void Elegir() {
    using (var f = new OpenFileDialog { Filter = L.T("Imágenes", "Images") + "|*.png;*.jpg;*.jpeg;*.gif;*.bmp" }) if (f.ShowDialog(this) == DialogResult.OK) Cargar(f.FileName);
  }
  void Cargar(string ruta) {
    try { using (var m = new MemoryStream(File.ReadAllBytes(ruta))) using (var i = Image.FromStream(m)) Poner(i); }
    catch { MessageBox.Show(this, L.T("No pude abrir esa imagen. Prueba con un PNG o JPG.", "I couldn't open that image. Try a PNG or JPG."), Text); }
  }
  void Pegar() { try { using (var i = Clipboard.GetImage()) if (i != null) Poner(i); } catch { } }
  public void Poner(Image i) {
    try {   // fotos de celular: respetar la orientacion
      if (i.PropertyIdList.Contains(0x112)) { int o = i.GetPropertyItem(0x112).Value[0]; i.RotateFlip(o == 3 ? RotateFlipType.Rotate180FlipNone : o == 6 ? RotateFlipType.Rotate90FlipNone : o == 8 ? RotateFlipType.Rotate270FlipNone : RotateFlipType.RotateNoneFlipNone); }
    } catch { }
    float e = Math.Min(1, 1600f / Math.Max(i.Width, i.Height));
    var b = new Bitmap(Math.Max(1, (int)(i.Width * e)), Math.Max(1, (int)(i.Height * e)), PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(i, new Rectangle(0, 0, b.Width, b.Height)); }
    lienzo.Poner(b);
  }
  void Previa() {
    bool hay = lienzo.Imagen != null; usar.Enabled = hay; otra.Text = hay ? L.T("Otra imagen...", "Another image...") : L.T("Elegir imagen...", "Choose image...");
    ayuda.Text = hay ? L.T("Arrastra el cuadro para centrarlo y sus bordes para recortar. La rueda del mouse también lo agranda o achica.", "Drag the box to center it and its edges to crop. The mouse wheel also makes it bigger or smaller.")
      : L.T("También puedes pegar una captura con Ctrl+V.", "You can also paste a screenshot with Ctrl+V.");
    var muestra = hay ? lienzo.Cortar(128) : null; var vieja = vista.Image;
    pintor.Muestra = muestra; vista.Image = pintor.Dibujar(k); pintor.Muestra = null;
    if (muestra != null) muestra.Dispose(); if (vieja != null) vieja.Dispose();
  }
  void Aceptar() { if (lienzo.Imagen == null) return; Resultado = lienzo.Cortar(256); DialogResult = DialogResult.OK; }
}

// La imagen con el cuadro de recorte. El cuadro siempre es cuadrado, como la ranura del panel
class Lienzo : Control {
  public Bitmap Imagen; public event Action Cambio, Pedir; readonly float k; RectangleF c; int agarre = -2; PointF desde; RectangleF antes;
  // agarres: x e y de cada uno (-1 izquierda/arriba, 0 centro, 1 derecha/abajo)
  static readonly int[,] G = { { -1, -1 }, { 0, -1 }, { 1, -1 }, { 1, 0 }, { 1, 1 }, { 0, 1 }, { -1, 1 }, { -1, 0 } };
  public Lienzo(float k) { this.k = k; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true); BackColor = Color.FromArgb(14, 12, 9); Cursor = Cursors.Hand; }
  public void Poner(Bitmap b) {
    if (Imagen != null) Imagen.Dispose(); Imagen = b; float l = Math.Min(b.Width, b.Height);
    c = new RectangleF((b.Width - l) / 2, (b.Height - l) / 2, l, l); Cursor = Cursors.Default; Focus(); Avisar();
  }
  void Avisar() { Invalidate(); if (Cambio != null) Cambio(); }
  float Z { get { return Math.Min((Width - 40 * k) / Imagen.Width, (Height - 40 * k) / Imagen.Height); } }
  PointF O { get { return new PointF((Width - Imagen.Width * Z) / 2, (Height - Imagen.Height * Z) / 2); } }
  RectangleF Pantalla { get { var o = O; float z = Z; return new RectangleF(o.X + c.X * z, o.Y + c.Y * z, c.Width * z, c.Height * z); } }
  public Bitmap Cortar(int n) {
    var b = new Bitmap(n, n, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; float e = n / c.Width; g.DrawImage(Imagen, -c.X * e, -c.Y * e, Imagen.Width * e, Imagen.Height * e); }
    return b;
  }
  void Fijar(float x, float y, float l) {   // el centro nunca sale de la imagen
    float max = 1.6f * Math.Max(Imagen.Width, Imagen.Height), min = Math.Max(4, Math.Min(Imagen.Width, Imagen.Height) * .04f), n = Math.Max(min, Math.Min(max, l));
    float cx = Math.Max(0, Math.Min(Imagen.Width, x + l / 2)), cy = Math.Max(0, Math.Min(Imagen.Height, y + l / 2));
    c = new RectangleF(cx - n / 2, cy - n / 2, n, n); Avisar();
  }
  int Sobre(Point p) {   // -2 fuera, -1 adentro, 0..7 agarre
    var r = Pantalla; float t = 11 * k;
    for (int i = 0; i < 8; i++) if (Math.Abs(p.X - (r.X + r.Width * (G[i, 0] + 1) / 2)) < t && Math.Abs(p.Y - (r.Y + r.Height * (G[i, 1] + 1) / 2)) < t) return i;
    return r.Contains(p) ? -1 : -2;
  }
  protected override void OnMouseDown(MouseEventArgs e) {
    base.OnMouseDown(e); Focus();
    if (Imagen == null) { if (Pedir != null) Pedir(); return; }
    agarre = Sobre(e.Location); desde = e.Location; antes = c;
  }
  protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); agarre = -2; }
  protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); if (Imagen != null) { float n = c.Width * (e.Delta > 0 ? .92f : 1 / .92f); Fijar(c.X + (c.Width - n) / 2, c.Y + (c.Width - n) / 2, n); } }
  protected override void OnMouseMove(MouseEventArgs e) {
    base.OnMouseMove(e); if (Imagen == null) return;
    if (e.Button != MouseButtons.Left || agarre == -2) {
      int s = Sobre(e.Location); Cursor = s == -2 ? Cursors.Default : s == -1 ? Cursors.SizeAll : G[s, 0] == 0 ? Cursors.SizeNS : G[s, 1] == 0 ? Cursors.SizeWE : G[s, 0] == G[s, 1] ? Cursors.SizeNWSE : Cursors.SizeNESW; return;
    }
    Arrastrar(agarre, (e.X - desde.X) / Z, (e.Y - desde.Y) / Z);
  }
  public void Arrastrar(int a, float dx, float dy) {
    if (a == -1) { Fijar(antes.X + dx, antes.Y + dy, antes.Width); return; }
    int gx = G[a, 0], gy = G[a, 1]; float crece = gx == 0 ? dy * gy : gy == 0 ? dx * gx : Math.Max(dx * gx, dy * gy), l = Math.Max(4, antes.Width + crece);
    // el lado opuesto queda quieto
    float x = gx < 0 ? antes.Right - l : gx > 0 ? antes.X : antes.X + (antes.Width - l) / 2, y = gy < 0 ? antes.Bottom - l : gy > 0 ? antes.Y : antes.Y + (antes.Width - l) / 2;
    Fijar(x, y, l);
  }
  public void Empezar() { antes = c; }
  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
    using (var p = new Pen(Color.FromArgb(138, 106, 58), k)) {
      if (Imagen == null) {
        p.DashStyle = DashStyle.Dash; p.Width = 2 * k; g.DrawRectangle(p, 12 * k, 12 * k, Width - 24 * k, Height - 24 * k);
        using (var f = new Font("Tahoma", 17 * k, GraphicsUnit.Pixel)) TextRenderer.DrawText(g, L.T("Arrastra aquí la foto del material\no haz clic para elegirla", "Drop the material photo here\nor click to choose it"), f, ClientRectangle, Color.FromArgb(255, 233, 168), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        return;
      }
      g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }
    var o = O; float z = Z; var r = Pantalla;
    g.InterpolationMode = z > 2 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.Half;
    g.DrawImage(Imagen, o.X, o.Y, Imagen.Width * z, Imagen.Height * z);
    using (var reg = new Region(ClientRectangle)) { reg.Exclude(r); using (var b = new SolidBrush(Color.FromArgb(165, 8, 6, 4))) g.FillRegion(b, reg); }
    using (var n = new Pen(Color.Black, 4 * k)) g.DrawRectangle(n, r.X, r.Y, r.Width, r.Height);
    using (var q = new Pen(Color.FromArgb(255, 214, 130), 2 * k)) g.DrawRectangle(q, r.X, r.Y, r.Width, r.Height);
    float t = 5 * k; using (var b = new SolidBrush(Color.FromArgb(255, 233, 168))) using (var n = new Pen(Color.Black, k))
      for (int i = 0; i < 8; i++) { float x = r.X + r.Width * (G[i, 0] + 1) / 2 - t, y = r.Y + r.Height * (G[i, 1] + 1) / 2 - t; g.FillRectangle(b, x, y, 2 * t, 2 * t); g.DrawRectangle(n, x, y, 2 * t, 2 * t); }
  }
}

// ---------- Cambio la foto: ¿es un material nuevo?
class EsNuevo : Ventana {
  readonly TextBox nombre, meta; public int Meta { get { int n; return int.TryParse(meta.Text, out n) ? Math.Max(0, n) : 0; } } public string Nombre { get { return nombre.Text.Trim() == "" ? L.T("Materiales", "Materials") : nombre.Text.Trim(); } }
  public EsNuevo(Datos d, Image foto) : base("DSO Counter", 460, 402) {
    Texto(L.T("¿Es un material nuevo?", "Is this a new material?"), 18, 14, 424, 28, Claro, 20, ContentAlignment.MiddleCenter);
    using (var a = AbrirFoto(d, d.Icono)) Marco(a, 72, 56, 92);
    Marco(foto, 290, 56, 92); Texto(">", 178, 84, 104, 40, Tenue, 32, ContentAlignment.MiddleCenter);
    Texto(L.T("Anterior: ", "Previous: ") + d.Material, 20, 160, 204, 18, Claro, 13, ContentAlignment.MiddleCenter);
    Texto(d.Rondas.Count + " " + d.Vueltas.ToLower() + ", " + (d.Total + d.Pendiente) + L.T(" conseguidos", " obtained"), 20, 180, 204, 18, Tenue, 13, ContentAlignment.MiddleCenter);
    Texto(L.T("Foto nueva", "New photo"), 238, 160, 204, 18, Claro, 13, ContentAlignment.MiddleCenter);
    Texto(L.T("Nombre del material nuevo:", "New material name:"), 20, 212, 200, 24, ForeColor, 13, ContentAlignment.MiddleLeft);
    nombre = new TextBox { MaxLength = 28, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.FromArgb(14, 12, 9), ForeColor = Claro, Bounds = new Rectangle(S(222), S(212), S(218), S(24)) }; Controls.Add(nombre);
    Texto(L.T("Meta (opcional):", "Goal (optional):"), 20, 242, 200, 24, ForeColor, 13, ContentAlignment.MiddleLeft);
    meta = new TextBox { MaxLength = 6, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.FromArgb(14, 12, 9), ForeColor = Claro, Bounds = new Rectangle(S(222), S(242), S(218), S(24)) }; Controls.Add(meta);
    meta.KeyPress += (o, e) => { if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true; };
    Texto(L.T("Si es nuevo, el panel parte de cero y el anterior queda en el registro con su foto y sus vueltas.", "If it's new, the panel starts from zero and the previous one is kept in the log with its photo and runs."), 20, 276, 422, 36, Tenue);
    AcceptButton = Boton(L.T("Sí, es nuevo", "Yes, it's new"), 20, 318, 204, 38, () => DialogResult = DialogResult.Yes, true);
    Boton(L.T("No, solo cambio la foto", "No, just the photo"), 236, 318, 204, 38, () => DialogResult = DialogResult.No);
    Texto(L.T("Cierra esta ventana para cancelar.", "Close this window to cancel."), 20, 368, 420, 18, Tenue, 13, ContentAlignment.MiddleCenter);
  }
}

// ---------- Registro de materiales anteriores
class Registro : Ventana {
  public Anterior Elegido;
  public Registro(Datos d) : base(L.T("Farmeos anteriores", "Previous farming"), 540, d.Anteriores.Count == 0 ? 90 : Math.Min(5, d.Anteriores.Count) * 78 + 20) {
    if (d.Anteriores.Count == 0) { Texto(L.T("Aún no hay nada. Cuando cambies de material o partas de cero, lo que llevabas quedará aquí.", "Nothing yet. When you change materials or start over, what you had will be kept here."), 20, 24, 500, 40, Tenue); return; }
    AutoScroll = true; int y = 14;
    foreach (var x in d.Anteriores) {
      var a = x;
      using (var f = AbrirFoto(d, a.Foto)) Marco(f, 16, y, 56);
      Texto(a.Nombre + (string.IsNullOrEmpty(a.Titulo) ? "" : "  ·  " + a.Titulo), 92, y + 4, 310, 18, Claro);
      Texto(a.Total + L.T(" en ", " in ") + a.Rondas.Count + " " + d.Vueltas.ToLower() + (a.Rondas.Count > 0 ? "  (" + (a.Total / (double)a.Rondas.Count).ToString("0.##") + L.T(" por vuelta)", " per run)") : "") + (a.Meta > 0 ? L.T("  meta ", "  goal ") + a.Meta : ""), 92, y + 24, 310, 18, ForeColor);
      int tip = Datos.Tipica(a.Tiempos); double ph = Datos.PorHora(a.Rondas, a.Tiempos ?? new List<int>());
      Texto((a.Desde == a.Hasta ? a.Hasta : a.Desde + L.T(" al ", " to ") + a.Hasta) + (tip > 0 ? "   ·   " + Datos.Reloj(tip) + L.T(" c/u,  ", " each,  ") + ph.ToString("0.#") + L.T(" por hora", " per hour") : ""), 92, y + 43, 310, 18, Tenue);
      Boton(L.T("Retomar", "Resume"), 412, y + 14, 100, 32, () => { Elegido = a; DialogResult = DialogResult.OK; }); y += 78;
    }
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
  readonly Stopwatch mantener = new Stopwatch(), mantenerD = new Stopwatch(); const int MANTENER_MS = 500;
  static readonly Regex JUEGO = new Regex("^(dro_client|thinclient|drakensang)", RegexOptions.IgnoreCase);
  static readonly Regex OTROS = new Regex("^(chrome|msedge|firefox|zen|opera|opera_gx|brave|vivaldi|explorer|obs64|obs32|discord|claude|notepad|code|powershell|steam|steamwebhelper)$", RegexOptions.IgnoreCase);

  public Avisos Av; readonly Stopwatch cron = new Stopwatch(); readonly List<string> cola = new List<string>(); int colaHasta;   // cron: solo corre con el juego al frente
  public App(Datos d, EventWaitHandle s) {
    D = d; senal = s; pintor = new Pintor(d); Panel = new Panel_(d, pintor); Av = new Avisos(d); MainForm = null;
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
    m.Items.Add(L.T("Cambiar material", "Change material"), null, (o, e) => { if (aj == null) Abrir(false); CambiarFoto(aj); });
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
    foreach (var n in new[] { "rondas.html", "panel.png", "cajon.png", "ranura-no.png", "ranura-si.png" }) try {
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
    if (MessageBox.Show(L.T("¿Borrar las vueltas de esta sesión? Quedan guardadas en Farmeos anteriores.", "Clear this session's runs? They are kept in Previous farming."), "DSO Counter", MessageBoxButtons.YesNo) == DialogResult.Yes) { D.Reiniciar(); Desde0(0); Refrescar(); if (aj != null) aj.Recargar(); }
  }
  // foto nueva: recortar, y si ya habia un material, preguntar si es otro
  public void CambiarFoto(IWin32Window dueno) {
    Bitmap foto;
    using (var r = new Recortar(D, pintor)) { if (r.ShowDialog(dueno) != DialogResult.OK) return; foto = r.Resultado; }
    using (foto) {
      string nombre = null; int meta = 0;
      if (D.HayProgreso || D.Icono != "") using (var p = new EsNuevo(D, foto)) {
        var q = p.ShowDialog(dueno);
        if (q == DialogResult.Cancel) return;
        if (q == DialogResult.Yes) { nombre = p.Nombre; meta = p.Meta; }
      }
      string n = "icono-" + DateTime.Now.ToString("yyyyMMddHHmmss") + ".png";
      try { foto.Save(D.Ruta(n), ImageFormat.Png); }
      catch (Exception e) { MessageBox.Show(L.T("No pude guardar la foto: ", "Could not save the photo: ") + e.Message, "DSO Counter"); return; }
      if (nombre != null) { D.MaterialNuevo(nombre, n, meta); Desde0(0); } else D.Icono = n;
    }
    Refrescar(); if (aj != null) aj.Recargar();
  }
  public void VerRegistro(IWin32Window dueno) {
    using (var r = new Registro(D)) if (r.ShowDialog(dueno) == DialogResult.OK) { D.Retomar(r.Elegido); Desde0(0); Refrescar(); if (aj != null) aj.Recargar(); }
  }
  void Salir() { reloj.Stop(); bandeja.Visible = false; D.Guardar(); ExitThread(); }
  public void AlternarBono() { Av.Alternar(DateTime.Now); Sellar(); D.Guardar(); Panel.Cuenta = Av.Cuenta(DateTime.Now); Panel.Avisar(D.BonoNombre + (Av.Corriendo ? L.T(": en marcha", ": running") : L.T(": detenido", ": stopped"))); if (aj != null) { aj.PintarBono(); aj.PintarVista(); } }
  void TicAvisos() {   // unas 4 veces por segundo
    var ahora = DateTime.Now;
    foreach (var t in Av.Revisar(ahora)) cola.Add(t);
    string c = Av.Cuenta(ahora);
    if (c != Panel.Cuenta) { if (c == null) { Sellar(); D.Guardar(); } Panel.Cuenta = c; Panel.Pintar(); if (aj != null) { aj.PintarBono(); aj.PintarVista(); } }
    if (cola.Count > 0 && Environment.TickCount - colaHasta > 0) {
      string t = cola[0]; cola.RemoveAt(0); colaHasta = Environment.TickCount + 6500; if (D.Sonido) Avisos.Sonar();
      if (enJuego) Panel.Avisar(t, 6000); else { avisoVersion = false; bandeja.ShowBalloonTip(6000, "DSO Counter", t, ToolTipIcon.None); }
    }
  }
  // segundos de la vuelta en curso: descuenta la espera y suma lo que traia una vuelta reabierta
  double espera; double Segundos { get { return D.Recuperado + Math.Max(0, cron.Elapsed.TotalSeconds - espera); } }
  static long Ahora { get { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; } }
  void Sellar() { D.CronoBase = Math.Round(D.Recuperado + cron.Elapsed.TotalSeconds - espera, 2); D.CronoDesde = cron.IsRunning ? Ahora : 0; D.BonoFin = Av.FinBono; }
  void Desde0(double esperar) { espera = esperar; cron.Reset(); if (enJuego) cron.Start(); }
  void TicTiempo() {
    if (enJuego != cron.IsRunning) { if (enJuego) cron.Start(); else cron.Stop(); Sellar(); D.Guardar(); }
    string t = Datos.Reloj((int)Segundos); bool q = !cron.IsRunning || cron.Elapsed.TotalSeconds < espera;
    if (t == Panel.Tiempo && q == Panel.TiempoQuieto) return;
    Panel.Tiempo = t; Panel.TiempoQuieto = q; if (D.VerTiempo) { Panel.Pintar(); if (aj != null) aj.PintarVista(); }
  }
  void Refrescar() { Sellar(); D.Guardar(); Panel.Pintar(); if (aj != null) aj.PintarVista(); }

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
    TicTiempo();
    if (tics % 16 == 0) TicAvisos();
    if (desde.Elapsed.TotalHours >= 6) Buscar(false);
    if (avisar && !enJuego && aj == null) {   // nunca en medio de la partida
      avisar = false; avisoVersion = true;
      bandeja.ShowBalloonTip(8000, L.T("Hay una versión nueva", "New version available"), L.T("Haz clic aquí para actualizar a la ", "Click here to update to ") + Act.Texto + ".", ToolTipIcon.None);
    }
    if (enJuego && tics % 4 == 0) Win.CopiarCursor(Panel.Cuerpo);
    if (aj != null && aj.Capturando) { aj.TicCaptura(); mantener.Reset(); mantenerD.Reset(); return; }
    bool combo = Win.Abajo(0x11) && Win.Abajo(0x10);   // Ctrl + Shift
    Teclas(Win.Abajo(D.TSumar), Win.Abajo(D.TDeshacer), Win.Abajo(D.TVuelta), enJuego && !combo);
    if (Recien("b", Win.Abajo(D.TBono)) && enJuego && !combo) AlternarBono();
    if (Recien("e", combo && Win.Abajo(0x45)) && enJuego) Abrir(false);
  }
  // Toque corto = material; mantenida = vuelta (o la vuelta con su propia tecla)
  public void Teclas(bool sumar, bool deshacer, bool vuelta, bool activo) {
    bool propia = D.TVuelta != 0, rs = Recien("s", sumar), rd = Recien("d", deshacer), rv = Recien("v", propia && vuelta);
    if (!activo) { mantener.Reset(); mantenerD.Reset(); return; }
    if (rv) Vuelta();
    if (rd) mantenerD.Restart();   // tocarla deshace; mantenerla vuelve el tiempo a 0
    if (mantenerD.IsRunning) {
      if (!deshacer) { mantenerD.Reset(); D.Deshacer(); D.ResumenOBS = null; Panel.Recoger(); Panel.Avisar(L.T("Deshecho", "Undone")); Refrescar(); }
      else if (mantenerD.ElapsedMilliseconds >= MANTENER_MS) { mantenerD.Reset(); TiempoCero(); }
    }
    if (rs) { if (propia) Material(); else mantener.Restart(); }
    if (!mantener.IsRunning) return;
    if (!sumar) { mantener.Reset(); Material(); }
    else if (mantener.ElapsedMilliseconds >= MANTENER_MS) { mantener.Reset(); Vuelta(); }
  }
  public void TiempoCero() { D.Recuperado = 0; Desde0(0); Panel.Avisar(L.T("Tiempo en 0", "Timer reset")); Refrescar(); TicTiempo(); }
  void Material() {
    D.Sumar(); Panel.Animar(false); Refrescar();
    if (D.Meta > 0 && D.Total + D.Pendiente == D.Meta) cola.Add(D.Material + L.T(": ¡meta lista!", ": goal reached!"));
  }
  public void Ensayo(string carpeta) {   // una vuelta completa, el resumen, los avisos y cada pestana de ajustes
    Action<int> espera = ms => { int t = Environment.TickCount; while (Environment.TickCount - t < ms) { Application.DoEvents(); Thread.Sleep(10); } };
    espera(500); reloj.Stop(); enJuego = true; Panel.Show(); TicTiempo(); Panel.Pintar();   // sin el reloj, que escondería el panel fuera del juego
    for (int i = 0; i < 5; i++) Material();
    Vuelta(); for (int i = 0; i < 80; i++) { espera(15); Panel.Tic(); TicTiempo(); }
    using (var b = new Bitmap(Screen.PrimaryScreen.Bounds.Width, Screen.PrimaryScreen.Bounds.Height)) { using (var g = Graphics.FromImage(b)) g.CopyFromScreen(0, 0, 0, 0, b.Size); b.Save(Path.Combine(carpeta, "captura.png")); }
    D.TBono = 0; Av.Alternar(DateTime.Now); TicAvisos(); espera(300); Avisos.Sonar();
    Abrir(false); for (int i = 0; i < 5; i++) { aj.Ver(i); espera(300); using (var b = new Bitmap(aj.Width, aj.Height)) { aj.DrawToBitmap(b, new Rectangle(Point.Empty, b.Size)); b.Save(Path.Combine(carpeta, "ajustes" + i + ".png")); } }
    aj.Close(); D.Deshacer(); Refrescar(); espera(200); TiempoCero(); if (Segundos > 1) throw new Exception("El tiempo no volvió a 0"); D.Reiniciar(); Refrescar();
    // recien compilada no puede creer que hay algo mas nuevo: seria pedir actualizar para siempre
    if (Actualizador.Actual.ToString() != Edicion.Numero || FileVersionInfo.GetVersionInfo(Assembly.GetExecutingAssembly().Location).FileVersion != Edicion.Numero) throw new Exception("Las versiones no coinciden: " + Actualizador.Actual);
    var act = new Actualizador(); if (act.Buscar()) throw new Exception("Se cree atrasada: " + Actualizador.Actual + " y hay " + act.Texto);
    reloj.Stop(); bandeja.Visible = false; Panel.Close();
  }
  void Vuelta() {
    D.Terminar((int)Math.Max(0, cron.Elapsed.TotalSeconds - espera)); Desde0(D.Espera); Panel.Animar(true);
    if (D.VerResumen) { var c = D.Resumen(); D.ResumenOBS = new Dictionary<string, object> { {"id", Ahora}, {"seg", D.ResumenSeg}, {"celdas", c} }; Panel.Resumir(c); }
    Refrescar();
  }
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
  // Prueba de arranque que corre en Windows antes de publicar: abre todo de verdad y deja lo que paso en un archivo
  static int Probar(string carpeta) {
    try {
      Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
      Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
      using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icono.ico")) App.Icono = new Icon(s);
      using (var senal = new EventWaitHandle(false, EventResetMode.AutoReset)) {
        var d = new Datos(carpeta); d.PonerIdioma("es"); d.Bienvenida = true; d.Meta = 5;
        new App(d, senal).Ensayo(carpeta);
      }
      File.WriteAllText(Path.Combine(carpeta, "resultado.txt"), "OK"); return 0;
    } catch (Exception e) { File.WriteAllText(Path.Combine(carpeta, "resultado.txt"), e.ToString()); return 1; }
  }
  [STAThread]
  static void Main(string[] args) {
#if PRUEBA
    Prueba.Correr(args[0]);
#else
    if (args.Length == 2 && args[0] == "--probar") { Environment.ExitCode = Probar(args[1]); return; }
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
