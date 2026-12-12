// Discord Phoenix — lanceur
//
// Petite fenêtre pour activer ou désactiver Phoenix (la version de Discord réécrite en Rust)
// et ouvrir Discord dans la bonne version.
//
// Options sans fenêtre (pratiques pour des raccourcis) :
//   --phoenix   passe à Phoenix et ouvre Discord
//   --classic   passe à la version classique et ouvre Discord
//
// Discord installe les deux versions côte à côte dans %LOCALAPPDATA%\Discord
// (dossiers app-<version> et phoenix-<version>). Le fichier launcher_settings.toml
// indique laquelle le lanceur officiel (Discord.exe) doit ouvrir. Les deux versions
// peuvent tourner en même temps : pour changer de version, il faut donc fermer
// celle qui est ouverte avant de relancer Discord.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Discord Phoenix")]
[assembly: AssemblyDescription("Lanceur pour activer ou désactiver Phoenix et ouvrir Discord")]
[assembly: AssemblyProduct("Discord Phoenix")]
[assembly: AssemblyCopyright("Outil non officiel, non affilié à Discord Inc.")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]
[assembly: AssemblyInformationalVersion("1.1.0")]

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        Native.EnableDpiAwareness();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        string mode = null;
        foreach (string arg in args)
        {
            string s = arg.Trim().TrimStart('-', '/').ToLowerInvariant();
            if (s == "phoenix") mode = DiscordInstall.Phoenix;
            else if (s == "classic" || s == "classique") mode = DiscordInstall.Classic;
        }

        if (mode != null) return RunHeadless(mode);

        Application.Run(new PhoenixForm());
        return 0;
    }

    // Bascule directement, sans fenêtre.
    static int RunHeadless(string target)
    {
        const string title = "Discord Phoenix";
        if (!DiscordInstall.IsInstalled)
        {
            if (MessageBox.Show("Discord n'est pas installé sur ce PC.\n\nOuvrir la page de téléchargement officielle ?",
                    title, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                DiscordInstall.OpenDownloadPage();
            return 1;
        }

        if (DiscordInstall.InstalledVersion(target) == null)
        {
            string what = target == DiscordInstall.Phoenix
                ? "Phoenix n'est pas encore installé"
                : "La version classique n'est pas encore installée";
            if (MessageBox.Show(what + " sur ce PC.\n\nL'installer maintenant avec l'installeur officiel de Discord ?",
                    title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return 1;
        }

        string error = DiscordInstall.SwitchAndLaunch(target, true, null);
        if (error != null)
        {
            MessageBox.Show(error, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
        return 0;
    }
}

// Tout ce qui touche à l'installation de Discord.
static class DiscordInstall
{
    public const string Phoenix = "phoenix";
    public const string Classic = "app";

    static readonly Regex ProgressPattern = new Regex(@"downloaded (\d+)%, installed (\d+)%");

    public static string Root
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Discord"); }
    }

    static string Launcher { get { return Path.Combine(Root, "Discord.exe"); } }
    static string Bootstrap { get { return Path.Combine(Root, "updater_bootstrap.exe"); } }
    static string SettingsFile { get { return Path.Combine(Root, "launcher_settings.toml"); } }

    public static bool IsInstalled
    {
        get { return File.Exists(Launcher) && File.Exists(Bootstrap); }
    }

    public static void OpenDownloadPage()
    {
        Process.Start(new ProcessStartInfo("https://discord.com/download") { UseShellExecute = true });
    }

    // Version installée la plus récente d'une distribution ("phoenix" ou "app"), ou null.
    public static string InstalledVersion(string distribution)
    {
        if (!Directory.Exists(Root)) return null;
        string best = null;
        Version bestVersion = null;
        foreach (string dir in Directory.GetDirectories(Root, distribution + "-*"))
        {
            if (!File.Exists(Path.Combine(dir, "Discord.exe"))) continue;
            string name = Path.GetFileName(dir).Substring(distribution.Length + 1);
            Version v;
            if (!Version.TryParse(name, out v)) v = new Version(0, 0);
            if (bestVersion == null || v > bestVersion) { bestVersion = v; best = name; }
        }
        return best;
    }

    public static string ReadSetting()
    {
        try
        {
            Match m = Regex.Match(File.ReadAllText(SettingsFile), "distribution\\s*=\\s*\"(\\w+)\"");
            if (m.Success && m.Groups[1].Value == Phoenix) return Phoenix;
        }
        catch { }
        return Classic;
    }

    public static void WriteSetting(string distribution)
    {
        File.WriteAllText(SettingsFile, "distribution = \"" + distribution + "\"\n", new UTF8Encoding(false));
    }

    static void TryWriteSetting(string distribution)
    {
        try { WriteSetting(distribution); } catch { }
    }

    static bool InDistribution(string path, string distribution)
    {
        return path != null &&
            path.StartsWith(Path.Combine(Root, distribution + "-"), StringComparison.OrdinalIgnoreCase);
    }

    // Quelle(s) version(s) de Discord tournent en ce moment.
    public static void GetRunning(out bool phoenix, out bool classic)
    {
        phoenix = false;
        classic = false;
        foreach (Process p in Process.GetProcessesByName("Discord"))
        {
            string path = Native.ProcessPath(p);
            p.Dispose();
            if (InDistribution(path, Phoenix)) phoenix = true;
            else if (InDistribution(path, Classic)) classic = true;
        }
    }

    // Ferme toutes les versions de Discord (et leurs processus d'aide).
    static void CloseDiscord()
    {
        var targets = new List<Process>();
        foreach (Process p in Process.GetProcesses())
        {
            string path = Native.ProcessPath(p);
            if (InDistribution(path, Phoenix) || InDistribution(path, Classic)) targets.Add(p);
            else p.Dispose();
        }
        foreach (Process p in targets) { try { p.Kill(); } catch { } }
        foreach (Process p in targets) { try { p.WaitForExit(5000); } catch { } p.Dispose(); }
        Thread.Sleep(800);
    }

    // Installe une distribution avec l'installeur officiel de Discord.
    static int Install(string distribution, bool showInstallerWindow, Action<double, string> progress)
    {
        var psi = new ProcessStartInfo(Bootstrap)
        {
            Arguments = (showInstallerWindow ? "" : "--no-gui ") +
                "--distribution " + distribution + " \"" + Root + "\" stable",
            WorkingDirectory = Root,
            UseShellExecute = false,
            CreateNoWindow = !showInstallerWindow,
            RedirectStandardOutput = !showInstallerWindow,
            RedirectStandardError = !showInstallerWindow
        };

        using (Process p = Process.Start(psi))
        {
            if (!showInstallerWindow)
            {
                DataReceivedEventHandler onLine = delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data == null || progress == null) return;
                    Match m = ProgressPattern.Match(e.Data);
                    if (!m.Success) return;
                    int downloaded = int.Parse(m.Groups[1].Value), installed = int.Parse(m.Groups[2].Value);
                    if (downloaded < 100) progress(0.85 * downloaded / 100.0, "Téléchargement");
                    else progress(0.85 + 0.15 * installed / 100.0, "Installation");
                };
                p.OutputDataReceived += onLine;
                p.ErrorDataReceived += onLine;
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
            }
            p.WaitForExit();
            return p.ExitCode;
        }
    }

    // Passe sur une version (en l'installant si besoin), ferme Discord s'il tourne dans
    // l'autre version, puis ouvre Discord. Renvoie null si tout va bien, sinon un message.
    public static string SwitchAndLaunch(string target, bool showInstallerWindow, Action<double, string> progress)
    {
        string previous = ReadSetting();
        try { WriteSetting(target); }
        catch (Exception e) { return "Impossible de changer de version : " + e.Message; }

        if (InstalledVersion(target) == null)
        {
            if (progress != null) progress(0, "Téléchargement");
            int code;
            try { code = Install(target, showInstallerWindow, progress); }
            catch (Exception e)
            {
                TryWriteSetting(previous);
                return "Impossible de lancer l'installeur de Discord : " + e.Message;
            }
            if (InstalledVersion(target) == null)
            {
                TryWriteSetting(previous);
                return "L'installation a échoué (code " + code + ")." +
                    (target == Phoenix ? " Phoenix n'est peut-être pas encore disponible pour ce compte." : "");
            }
        }

        bool runningPhoenix, runningClassic;
        GetRunning(out runningPhoenix, out runningClassic);
        bool runningOther = target == Phoenix ? runningClassic : runningPhoenix;
        if (runningOther)
        {
            if (progress != null) progress(-1, "Redémarrage de Discord");
            CloseDiscord();
        }

        if (progress != null) progress(-1, "Ouverture de Discord");
        try
        {
            Process.Start(new ProcessStartInfo(Launcher) { WorkingDirectory = Root, UseShellExecute = true });
        }
        catch (Exception e)
        {
            return "Impossible d'ouvrir Discord : " + e.Message;
        }
        return null;
    }
}

// La fenêtre, entièrement dessinée à la main.
sealed class PhoenixForm : Form
{
    // Dimensions de référence (à 100 % d'échelle), multipliées par S à l'affichage.
    const float W = 460, H = 600, IconSize = 136;

    enum Hit { None, Primary, Secondary, Minimize, Close }

    sealed class Ember { public double X, Y, Vy, Size, Phase, Life, Age; }

    readonly float S;
    readonly System.Windows.Forms.Timer timer;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Random rnd = new Random();
    readonly List<Ember> embers = new List<Ember>();
    readonly StringFormat centered = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
    readonly StringFormat typoCentered;

    Bitmap background, icon;
    Bitmap[] iconGlow, ambientGlow, buttonGlow;
    float buttonGlowWidth;
    Font titleFont, subtitleFont, chipFont, buttonFont, hintFont, secondaryFont;

    // État de Discord
    bool discordInstalled, runningPhoenix, runningClassic;
    string setting, phoenixVersion, classicVersion;

    // Textes et zones cliquables
    string chipText, primaryText, primaryHint, secondaryText, secondaryHint;
    Color chipDot;
    RectangleF iconRect, chipRect, primaryRect, hintRect, secondaryRect, minRect, closeRect;

    // Animations
    Hit hover = Hit.None, pressed = Hit.None;
    double hoverPrimary, hoverSecondary, hoverMin, hoverClose;
    double reveal, breathe, lastTime, nextRefresh;

    // Action en cours
    bool busy, installing;
    double progressTarget = -1, progressShown, closeAt = -1;
    string busyText, errorText;

    public PhoenixForm()
    {
        typoCentered = (StringFormat)StringFormat.GenericTypographic.Clone();
        typoCentered.Alignment = StringAlignment.Center;
        typoCentered.LineAlignment = StringAlignment.Center;
        typoCentered.FormatFlags |= StringFormatFlags.NoWrap;

        Text = "Discord Phoenix";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        KeyPreview = true;
        BackColor = Color.FromArgb(15, 6, 5);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        using (Graphics g = CreateGraphics()) S = g.DpiX / 96f;
        ClientSize = new Size(Px(W), Px(H));

        CreateAssets();
        iconRect = new RectangleF(F((W - IconSize) / 2), F(88), F(IconSize), F(IconSize));
        hintRect = new RectangleF(F(40), F(442), F(W - 80), F(40));
        minRect = new RectangleF(F(W - 82), F(12), F(32), F(28));
        closeRect = new RectangleF(F(W - 46), F(12), F(32), F(28));

        for (int i = 0; i < 18; i++) embers.Add(NewEmber(true));
        RefreshState();

        timer = new System.Windows.Forms.Timer { Interval = 33 };
        timer.Tick += delegate { Tick(); };
        timer.Start();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.Style |= 0x00020000 | 0x00080000;   // WS_MINIMIZEBOX | WS_SYSMENU : réduire depuis la barre des tâches
            cp.ClassStyle |= 0x00020000;           // CS_DROPSHADOW : ombre portée
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.StyleWindow(Handle, Color.FromArgb(240, 168, 104));
    }

    // ---------- Ressources ----------

    void CreateAssets()
    {
        background = Gfx.Fire(Px(W), Px(H), S);

        icon = CreateIcon(Px(IconSize));

        SizeF iconBox = new SizeF(F(IconSize), F(IconSize));
        iconGlow = Gfx.GlowLevels(iconBox, F(IconSize * 0.235f), F(14), Color.FromArgb(255, 255, 104, 64), 24);
        ambientGlow = Gfx.GlowLevels(iconBox, F(IconSize * 0.235f), F(36), Color.FromArgb(255, 255, 84, 44), 10);

        titleFont = MakeFont(36, "Bold");
        subtitleFont = MakeFont(14, "Regular");
        chipFont = MakeFont(12.5f, "Medium");
        buttonFont = MakeFont(15, "SemiBold");
        hintFont = MakeFont(12.5f, "Regular");
        secondaryFont = MakeFont(13, "Medium");
    }

    // Icône : carré arrondi en dégradé rouge, logo blanc (repris de phoenix.png, sans le
    // quadrillage) avec une légère ombre, et un liseré clair.
    Bitmap CreateIcon(int size)
    {
        float radius = size * 0.235f;
        RectangleF box = new RectangleF(0, 0, size, size);

        // Masque du logo : les pixels blancs de phoenix.png
        float[] logo = null;
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("phoenix.png"))
        {
            if (s != null)
            {
                using (var src = new Bitmap(s))
                using (var scaled = new Bitmap(size, size, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(scaled))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(src, new Rectangle(0, 0, size, size));
                    }
                    int[] px = Gfx.ReadPixels(scaled);
                    logo = new float[px.Length];
                    for (int i = 0; i < px.Length; i++)
                    {
                        int a = (px[i] >> 24) & 0xFF, r = (px[i] >> 16) & 0xFF, gr = (px[i] >> 8) & 0xFF, b = px[i] & 0xFF;
                        int lowest = Math.Min(r, Math.Min(gr, b));
                        logo[i] = (float)(Clamp01((lowest - 150) / 90.0) * a / 255.0);
                    }
                }
            }
        }

        var result = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(result))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;

            using (GraphicsPath p = Gfx.RoundRect(box, radius))
            using (var fill = new LinearGradientBrush(Inflate(box), Color.FromArgb(232, 66, 46), Color.FromArgb(197, 88, 66), LinearGradientMode.Vertical))
                g.FillPath(fill, p);

            if (logo != null)
            {
                using (Bitmap shadow = Gfx.MaskBitmap(logo, size, size, Color.FromArgb(120, 26, 14), Color.FromArgb(120, 26, 14), 0.45, Math.Max(1, size / 70)))
                    g.DrawImage(shadow, new Rectangle(0, (int)Math.Round(size * 0.02f), size, size));
                using (Bitmap mark = Gfx.MaskBitmap(logo, size, size, Color.White, Color.FromArgb(236, 192, 188), 1.0, 0))
                    g.DrawImage(mark, new Rectangle(0, 0, size, size));
            }

            using (GraphicsPath p = Gfx.RoundRect(new RectangleF(0.5f, 0.5f, size - 1, size - 1), radius))
            using (var rim = new LinearGradientBrush(Inflate(box), Color.FromArgb(60, 255, 214, 196), Color.FromArgb(130, 255, 196, 176), LinearGradientMode.Vertical))
            using (var pen = new Pen(rim, Math.Max(1f, S)))
                g.DrawPath(pen, p);
        }
        return result;
    }

    // Police de Discord : gg sans est propriétaire et n'est pas fournie sous forme de fichier.
    // On prend Inter si elle est installée (très proche), puis Noto Sans (la police de secours
    // de Discord), puis Segoe UI.
    static HashSet<string> installedFonts;

    Font MakeFont(float px, string weight)
    {
        if (installedFonts == null)
        {
            installedFonts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var collection = new InstalledFontCollection())
                foreach (FontFamily family in collection.Families) installedFonts.Add(family.Name);
        }

        bool bold = weight == "Bold";
        FontStyle style = bold ? FontStyle.Bold : FontStyle.Regular;
        foreach (string baseName in new[] { "Inter", "Noto Sans" })
        {
            string name = weight == "Regular" || bold ? baseName : baseName + " " + weight;
            if (installedFonts.Contains(name)) return new Font(name, px * S, style, GraphicsUnit.Pixel);
        }

        string segoe = weight == "Regular" || bold ? "Segoe UI" : "Segoe UI Semibold";
        if (installedFonts.Contains(segoe)) return new Font(segoe, px * S, style, GraphicsUnit.Pixel);
        return new Font(FontFamily.GenericSansSerif, px * S, weight == "Regular" ? FontStyle.Regular : FontStyle.Bold, GraphicsUnit.Pixel);
    }

    // ---------- État ----------

    void RefreshState()
    {
        discordInstalled = DiscordInstall.IsInstalled;
        setting = DiscordInstall.ReadSetting();
        phoenixVersion = DiscordInstall.InstalledVersion(DiscordInstall.Phoenix);
        classicVersion = DiscordInstall.InstalledVersion(DiscordInstall.Classic);
        DiscordInstall.GetRunning(out runningPhoenix, out runningClassic);
        UpdateTexts();
        nextRefresh = clock.Elapsed.TotalSeconds + 1.5;
    }

    void UpdateTexts()
    {
        bool phoenixOn = setting == DiscordInstall.Phoenix;

        if (!discordInstalled)
        {
            chipText = "Discord n'est pas installé";
            chipDot = Color.FromArgb(255, 120, 96);
            primaryText = "Télécharger Discord";
            primaryHint = "Ouvre la page de téléchargement officielle de Discord.";
            secondaryText = null;
            secondaryHint = null;
        }
        else
        {
            if (phoenixOn)
            {
                chipText = "Phoenix activé  ·  " + (phoenixVersion ?? "pas encore installé");
                chipDot = Color.FromArgb(255, 184, 76);
            }
            else
            {
                chipText = "Version classique" + (classicVersion != null ? "  ·  " + classicVersion : "");
                chipDot = Color.FromArgb(176, 160, 152);
            }

            if (phoenixVersion == null) primaryText = "Installer Phoenix";
            else if (!phoenixOn) primaryText = "Passer à Phoenix";
            else if (runningClassic) primaryText = "Redémarrer en Phoenix";
            else primaryText = "Ouvrir Phoenix";

            if (phoenixVersion == null) primaryHint = "Phoenix sera téléchargé depuis Discord (environ 500 Mo).";
            else if (runningClassic) primaryHint = "Discord est ouvert : il va redémarrer en Phoenix.";
            else primaryHint = null;

            secondaryText = phoenixOn ? "Revenir à la version classique" : "Ouvrir la version classique";
            if (classicVersion == null) secondaryHint = "La version classique sera téléchargée depuis Discord.";
            else if (runningPhoenix) secondaryHint = "Discord est ouvert : il va redémarrer en version classique.";
            else secondaryHint = null;
        }

        using (Graphics g = CreateGraphics())
        {
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            SizeF chip = g.MeasureString(chipText, chipFont, PointF.Empty, StringFormat.GenericTypographic);
            float cw = chip.Width + F(46);
            chipRect = new RectangleF((F(W) - cw) / 2, F(326), cw, F(30));

            // Bouton principal : largeur ajustée au texte, comme sur la référence
            SizeF label = g.MeasureString(primaryText, buttonFont, PointF.Empty, StringFormat.GenericTypographic);
            float bw = (float)Math.Ceiling(Math.Max(F(210), label.Width + F(64)));
            primaryRect = new RectangleF((float)Math.Round((F(W) - bw) / 2), F(384), bw, F(46));
            if (buttonGlow == null || buttonGlowWidth != bw)
            {
                buttonGlow = Gfx.GlowLevels(primaryRect.Size, F(10), F(12), Color.FromArgb(255, 255, 108, 64), 20);
                buttonGlowWidth = bw;
            }

            if (secondaryText != null)
            {
                SizeF sec = g.MeasureString(secondaryText, secondaryFont, PointF.Empty, StringFormat.GenericTypographic);
                float sw = sec.Width + F(28);
                secondaryRect = new RectangleF((F(W) - sw) / 2, F(486), sw, F(30));
            }
            else secondaryRect = RectangleF.Empty;
        }
        Invalidate();
    }

    // ---------- Actions ----------

    void Act(bool primary)
    {
        if (busy || closeAt >= 0) return;
        if (!discordInstalled)
        {
            DiscordInstall.OpenDownloadPage();
            return;
        }

        string target = primary ? DiscordInstall.Phoenix : DiscordInstall.Classic;
        installing = DiscordInstall.InstalledVersion(target) == null;
        busy = true;
        errorText = null;
        progressShown = 0;
        progressTarget = installing ? 0 : -1;
        busyText = installing ? "Téléchargement" : "Ouverture de Discord…";

        var worker = new Thread(delegate()
        {
            string error = DiscordInstall.SwitchAndLaunch(target, false, delegate(double fraction, string phase)
            {
                Post(delegate
                {
                    progressTarget = fraction;
                    busyText = fraction >= 0 ? phase : phase + "…";
                });
            });
            Post(delegate
            {
                if (error == null)
                {
                    progressTarget = -1;
                    busyText = "C'est parti !";
                    closeAt = clock.Elapsed.TotalSeconds + 0.9;
                }
                else
                {
                    busy = false;
                    installing = false;
                    errorText = error;
                    RefreshState();
                }
            });
        });
        worker.IsBackground = true;
        worker.Start();
    }

    void Post(Action action)
    {
        try { if (IsHandleCreated && !IsDisposed) BeginInvoke(action); }
        catch (InvalidOperationException) { }
    }

    // ---------- Animation ----------

    void Tick()
    {
        double now = clock.Elapsed.TotalSeconds;
        double dt = Math.Min(0.1, now - lastTime);
        lastTime = now;

        if (closeAt >= 0 && now >= closeAt)
        {
            closeAt = -1;
            timer.Stop();
            Close();
            return;
        }
        if (WindowState == FormWindowState.Minimized) return;

        int interval = ActiveForm == this ? 33 : 66;
        if (timer.Interval != interval) timer.Interval = interval;

        reveal = Math.Min(1, reveal + dt / 0.7);
        breathe = 0.5 + 0.5 * Math.Sin(now * 2 * Math.PI / 3.4);
        hoverPrimary = Approach(hoverPrimary, hover == Hit.Primary && !busy ? 1 : 0, dt);
        hoverSecondary = Approach(hoverSecondary, hover == Hit.Secondary && !busy ? 1 : 0, dt);
        hoverMin = Approach(hoverMin, hover == Hit.Minimize ? 1 : 0, dt);
        hoverClose = Approach(hoverClose, hover == Hit.Close ? 1 : 0, dt);
        if (progressTarget >= 0) progressShown += (progressTarget - progressShown) * Math.Min(1, dt * 5);

        for (int i = 0; i < embers.Count; i++)
        {
            Ember e = embers[i];
            e.Age += dt;
            e.Y -= e.Vy * dt;
            e.X += Math.Sin(e.Age * 1.4 + e.Phase) * 9 * dt;
            if (e.Age >= e.Life) embers[i] = NewEmber(false);
        }

        if (!busy && closeAt < 0 && now >= nextRefresh) RefreshState();
        Invalidate();
    }

    static double Approach(double value, double target, double dt)
    {
        return value + (target - value) * Math.Min(1, dt * 14);
    }

    Ember NewEmber(bool initial)
    {
        var e = new Ember();
        e.X = 20 + rnd.NextDouble() * (W - 40);
        e.Y = H - 10 - rnd.NextDouble() * 90;
        e.Vy = 14 + rnd.NextDouble() * 22;
        e.Size = 0.9 + rnd.NextDouble() * 1.7;
        e.Phase = rnd.NextDouble() * Math.PI * 2;
        e.Life = 3.5 + rnd.NextDouble() * 4;
        if (initial)
        {
            e.Age = rnd.NextDouble() * e.Life;
            e.Y -= e.Vy * e.Age;
        }
        return e;
    }

    // ---------- Souris et clavier ----------

    Hit HitTest(Point p)
    {
        if (closeRect.Contains(p)) return Hit.Close;
        if (minRect.Contains(p)) return Hit.Minimize;
        if (busy) return Hit.None;
        if (primaryRect.Contains(p)) return Hit.Primary;
        if (secondaryText != null && secondaryRect.Contains(p)) return Hit.Secondary;
        return Hit.None;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        hover = HitTest(e.Location);
        Cursor = hover == Hit.None ? Cursors.Default : Cursors.Hand;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hover = Hit.None;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Hit h = HitTest(e.Location);
        if (h == Hit.None)
        {
            // Pas de barre de titre : on déplace la fenêtre en la faisant glisser n'importe où.
            Native.ReleaseCapture();
            Native.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
            return;
        }
        pressed = h;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        Hit h = HitTest(e.Location);
        Hit was = pressed;
        pressed = Hit.None;
        if (e.Button != MouseButtons.Left || h != was) return;
        switch (h)
        {
            case Hit.Close: Close(); break;
            case Hit.Minimize: WindowState = FormWindowState.Minimized; break;
            case Hit.Primary: Act(true); break;
            case Hit.Secondary: Act(false); break;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) Close();
        else if (e.KeyCode == Keys.Enter) Act(true);
    }

    // ---------- Dessin ----------

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImage(background, new Rectangle(0, 0, background.Width, background.Height));
        g.CompositingMode = CompositingMode.SourceOver;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        double ease = 1 - Math.Pow(1 - reveal, 3);
        float op = (float)ease;
        float rise = F((float)((1 - ease) * 14));

        DrawEmbers(g, op);

        RectangleF ir = Offset(iconRect, rise);
        DrawGlow(g, ambientGlow, ir, op * 0.6);
        DrawGlow(g, iconGlow, ir, op * (0.42 + 0.36 * breathe));
        DrawIcon(g, ir, ease);

        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        RectangleF tr = new RectangleF(0, F(232) + rise, F(W), F(56));
        using (var brush = new SolidBrush(Gfx.Fade(Color.FromArgb(255, 242, 232), op)))
            g.DrawString("Phoenix", titleFont, brush, tr, centered);

        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using (var brush = new SolidBrush(Gfx.Fade(Color.FromArgb(226, 170, 142), op)))
            g.DrawString("Discord réécrit en Rust. Plus rapide, plus léger.", subtitleFont, brush,
                new RectangleF(0, F(290) + rise, F(W), F(22)), centered);

        DrawChip(g, Offset(chipRect, rise), op);
        DrawPrimary(g, Offset(primaryRect, rise), op);
        DrawHint(g, Offset(hintRect, rise), op);
        if (secondaryText != null) DrawSecondary(g, Offset(secondaryRect, rise), op);
        DrawWindowButton(g, minRect, hoverMin, false);
        DrawWindowButton(g, closeRect, hoverClose, true);
    }

    void DrawEmbers(Graphics g, float op)
    {
        foreach (Ember e in embers)
        {
            double life = e.Age / e.Life;
            if (life <= 0 || life >= 1) continue;
            double alpha = Math.Sin(Math.PI * life) * Clamp01((e.Y - H * 0.30) / (H * 0.25)) * op;
            if (alpha < 0.02) continue;
            float x = F((float)e.X), y = F((float)e.Y), r = F((float)e.Size);
            Color core = Gfx.Lerp(Color.FromArgb(255, 232, 160), Color.FromArgb(255, 128, 56), life);
            using (var b = new SolidBrush(Color.FromArgb((int)(alpha * 34), 255, 110, 40)))
                g.FillEllipse(b, x - r * 2.4f, y - r * 2.4f, r * 4.8f, r * 4.8f);
            using (var b = new SolidBrush(Color.FromArgb((int)(alpha * 235), core)))
                g.FillEllipse(b, x - r, y - r, r * 2, r * 2);
        }
    }

    void DrawGlow(Graphics g, Bitmap[] levels, RectangleF shape, double intensity)
    {
        int level = (int)Math.Round(Clamp01(intensity) * (levels.Length - 1));
        if (level <= 0) return;
        Bitmap b = levels[level];
        float x = shape.X + shape.Width / 2 - b.Width / 2f, y = shape.Y + shape.Height / 2 - b.Height / 2f;
        g.DrawImage(b, new Rectangle((int)Math.Round(x), (int)Math.Round(y), b.Width, b.Height));
    }

    void DrawIcon(Graphics g, RectangleF r, double ease)
    {
        if (ease >= 0.999)
        {
            g.DrawImage(icon, new Rectangle((int)Math.Round(r.X), (int)Math.Round(r.Y), icon.Width, icon.Height));
            return;
        }
        RectangleF sr = ScaleRect(r, (float)(0.92 + 0.08 * ease));
        InterpolationMode old = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        using (var attributes = new ImageAttributes())
        {
            var matrix = new ColorMatrix();
            matrix.Matrix33 = (float)ease;
            attributes.SetColorMatrix(matrix);
            g.DrawImage(icon, Rectangle.Round(sr), 0, 0, icon.Width, icon.Height, GraphicsUnit.Pixel, attributes);
        }
        g.InterpolationMode = old;
    }

    void DrawChip(Graphics g, RectangleF r, float op)
    {
        using (GraphicsPath p = Gfx.RoundRect(r, r.Height / 2))
        {
            using (var b = new SolidBrush(Gfx.Fade(Color.FromArgb(30, 255, 128, 76), op))) g.FillPath(b, p);
            using (var pen = new Pen(Gfx.Fade(Color.FromArgb(72, 255, 168, 118), op), Math.Max(1f, S))) g.DrawPath(pen, p);
        }
        float cx = r.X + F(16), cy = r.Y + r.Height / 2, dr = F(4);
        bool pulse = discordInstalled && setting == DiscordInstall.Phoenix;
        double halo = pulse ? 0.25 + 0.35 * breathe : 0.2;
        using (var b = new SolidBrush(Gfx.Fade(chipDot, op * halo)))
            g.FillEllipse(b, cx - dr * 2.4f, cy - dr * 2.4f, dr * 4.8f, dr * 4.8f);
        using (var b = new SolidBrush(Gfx.Fade(chipDot, op)))
            g.FillEllipse(b, cx - dr, cy - dr, dr * 2, dr * 2);
        using (var b = new SolidBrush(Gfx.Fade(Color.FromArgb(255, 230, 212), op)))
            g.DrawString(chipText, chipFont, b, new RectangleF(r.X + F(30), r.Y, r.Width - F(46), r.Height), typoCentered);
    }

    // Bouton rouge plein avec un fin liseré clair et un halo orangé, comme sur la référence.
    // Un peu plus clair au survol, un peu plus sombre au clic.
    void DrawPrimary(Graphics g, RectangleF r, float op)
    {
        bool down = pressed == Hit.Primary && hover == Hit.Primary;
        double glow = busy ? 0.55 + 0.2 * breathe : 0.62 + 0.3 * hoverPrimary;
        if (down) glow *= 0.8;
        DrawGlow(g, buttonGlow, r, op * glow);

        Color fill = Gfx.Lerp(Color.FromArgb(213, 87, 64), Color.FromArgb(224, 100, 76), hoverPrimary);
        if (down) fill = Color.FromArgb(194, 74, 54);
        Color track = Color.FromArgb(118, 42, 30);

        using (GraphicsPath p = Gfx.RoundRect(r, F(10)))
        {
            if (busy && progressTarget >= 0)
            {
                // Barre de progression dans le bouton
                using (var b = new SolidBrush(Gfx.Fade(track, op))) g.FillPath(b, p);
                RectangleF done = new RectangleF(r.X, r.Y, r.Width * (float)Clamp01(progressShown), r.Height);
                Region old = g.Clip;
                g.SetClip(done, CombineMode.Intersect);
                using (var b = new SolidBrush(Gfx.Fade(fill, op))) g.FillPath(b, p);
                g.Clip = old;
                old.Dispose();
            }
            else
            {
                if (busy) fill = Gfx.Lerp(fill, track, 0.3);
                using (var b = new SolidBrush(Gfx.Fade(fill, op))) g.FillPath(b, p);
            }
            using (var pen = new Pen(Gfx.Fade(Color.FromArgb(150, 246, 150, 124), op), Math.Max(1f, S)))
                g.DrawPath(pen, p);
        }

        string label = busy ? busyText : primaryText;
        if (busy && progressTarget >= 0) label += "  " + (int)Math.Round(Clamp01(progressShown) * 100) + " %";
        using (var b = new SolidBrush(Gfx.Fade(Color.White, op)))
            g.DrawString(label, buttonFont, b, r, centered);
    }

    void DrawHint(Graphics g, RectangleF r, float op)
    {
        string text;
        Color color = Color.FromArgb(212, 148, 120);
        if (errorText != null) { text = errorText; color = Color.FromArgb(255, 198, 124); }
        else if (busy) text = installing ? "Ne ferme pas cette fenêtre pendant l'installation." : null;
        else if (hover == Hit.Secondary) text = secondaryHint;
        else text = primaryHint;
        if (string.IsNullOrEmpty(text)) return;
        using (var b = new SolidBrush(Gfx.Fade(color, op)))
            g.DrawString(text, hintFont, b, r, centered);
    }

    void DrawSecondary(Graphics g, RectangleF r, float op)
    {
        double h = hoverSecondary;
        if (h > 0.01)
            using (GraphicsPath p = Gfx.RoundRect(r, r.Height / 2))
            using (var b = new SolidBrush(Gfx.Fade(Color.FromArgb(26, 255, 214, 190), op * h)))
                g.FillPath(b, p);
        Color c = Gfx.Lerp(Color.FromArgb(222, 166, 140), Color.FromArgb(255, 238, 226), h);
        if (busy) c = Gfx.Fade(c, 0.45);
        using (var b = new SolidBrush(Gfx.Fade(c, op)))
            g.DrawString(secondaryText, secondaryFont, b, r, typoCentered);
    }

    void DrawWindowButton(Graphics g, RectangleF r, double h, bool close)
    {
        if (h > 0.01)
            using (GraphicsPath p = Gfx.RoundRect(r, F(8)))
            using (var b = new SolidBrush(close
                ? Color.FromArgb((int)(220 * h), 196, 52, 36)
                : Color.FromArgb((int)(45 * h), 80, 24, 10)))
                g.FillPath(b, p);

        // Le coin est clair : traits foncés, qui passent en blanc sur la croix survolée
        Color glyph = close ? Gfx.Lerp(Color.FromArgb(220, 92, 32, 14), Color.White, h) : Color.FromArgb(220, 92, 32, 14);
        using (var pen = new Pen(glyph, F(1.5f)))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, k = F(5);
            if (close)
            {
                g.DrawLine(pen, cx - k, cy - k, cx + k, cy + k);
                g.DrawLine(pen, cx - k, cy + k, cx + k, cy - k);
            }
            else g.DrawLine(pen, cx - k, cy, cx + k, cy);
        }
    }

    // ---------- Petits utilitaires ----------

    int Px(float v) { return (int)Math.Round(v * S); }
    float F(float v) { return v * S; }
    static RectangleF Offset(RectangleF r, float dy) { r.Offset(0, dy); return r; }
    static RectangleF Inflate(RectangleF r) { r.Inflate(1, 1); return r; }
    static double Clamp01(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }

    static RectangleF ScaleRect(RectangleF r, float s)
    {
        float w = r.Width * s, h = r.Height * s;
        return new RectangleF(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
    }
}

// Dessin : fond "flammes", halos flous, formes arrondies.
static class Gfx
{
    public static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d < 1) { path.AddRectangle(r); return path; }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Color Lerp(Color a, Color b, double t)
    {
        t = Math.Max(0, Math.Min(1, t));
        return Color.FromArgb(
            (int)Math.Round(a.A + (b.A - a.A) * t), (int)Math.Round(a.R + (b.R - a.R) * t),
            (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));
    }

    public static Color Fade(Color c, double opacity)
    {
        int a = (int)Math.Round(c.A * Math.Max(0, Math.Min(1, opacity)));
        return Color.FromArgb(a, c.R, c.G, c.B);
    }

    // Fond sombre avec une lueur de feu sur les bords : jaune pâle en haut, en bas et dans
    // les coins, orange sur les côtés, puis un dégradé continu vers un centre bordeaux.
    // Profil mesuré sur l'image de référence.
    public static Bitmap Fire(int w, int h, float s)
    {
        double[] stops = { 0, 0.06, 0.12, 0.20, 0.32, 0.45, 0.55, 0.65, 0.75, 0.88, 1.00, 1.15, 1.30, 1.45 };
        double[,] colors = {
            { 32, 11, 12 }, { 40, 14, 12 }, { 52, 18, 14 }, { 78, 29, 23 }, { 112, 44, 33 },
            { 164, 68, 48 }, { 198, 84, 55 }, { 225, 104, 70 }, { 236, 124, 80 }, { 239, 158, 100 },
            { 245, 195, 118 }, { 250, 222, 138 }, { 253, 245, 152 }, { 255, 254, 166 } };
        int n = stops.Length;
        double scale = w / 2.0;
        var rnd = new Random(1234);
        int[] px = new int[w * h];

        for (int y = 0; y < h; y++)
        {
            double dy = Math.Min(y + 0.5, h - y - 0.5) / scale;
            double gv = 1.15 * Math.Exp(-dy / 0.26);               // haut et bas
            for (int x = 0; x < w; x++)
            {
                double dx = Math.Min(x + 0.5, w - x - 0.5) / scale;
                double gh = 0.88 * Math.Exp(-dx / 0.20);           // côtés
                double d = Math.Sqrt(gh * gh + gv * gv);            // intensité de la lueur

                double r, g, b;
                if (d <= stops[0]) { r = colors[0, 0]; g = colors[0, 1]; b = colors[0, 2]; }
                else if (d >= stops[n - 1]) { r = colors[n - 1, 0]; g = colors[n - 1, 1]; b = colors[n - 1, 2]; }
                else
                {
                    int i = 0;
                    while (d >= stops[i + 1]) i++;
                    double t = (d - stops[i]) / (stops[i + 1] - stops[i]);
                    r = colors[i, 0] + (colors[i + 1, 0] - colors[i, 0]) * t;
                    g = colors[i, 1] + (colors[i + 1, 1] - colors[i, 1]) * t;
                    b = colors[i, 2] + (colors[i + 1, 2] - colors[i, 2]) * t;
                }

                double noise = (rnd.NextDouble() - 0.5) * 3;   // léger grain contre les bandes de couleur
                px[y * w + x] = unchecked((int)0xFF000000) |
                    (Clamp255(r + noise) << 16) | (Clamp255(g + noise) << 8) | Clamp255(b + noise);
            }
        }
        return WritePixels(px, w, h, PixelFormat.Format32bppPArgb);
    }

    // Halo flou d'un rectangle arrondi, précalculé à plusieurs intensités.
    public static Bitmap[] GlowLevels(SizeF size, float radius, float sigma, Color color, int levels)
    {
        int pad = (int)Math.Ceiling(sigma * 3);
        int w = (int)Math.Ceiling(size.Width) + pad * 2, h = (int)Math.Ceiling(size.Height) + pad * 2;
        int[] alpha = new int[w * h];

        using (var mask = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(mask))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath p = RoundRect(new RectangleF(pad, pad, size.Width, size.Height), radius))
                    g.FillPath(Brushes.White, p);
            }
            int[] px = ReadPixels(mask);
            for (int i = 0; i < px.Length; i++) alpha[i] = (px[i] >> 24) & 0xFF;
        }

        int box = Math.Max(1, (int)Math.Round(sigma));
        for (int pass = 0; pass < 3; pass++)
        {
            BlurRows(alpha, w, h, box);
            BlurColumns(alpha, w, h, box);
        }

        var result = new Bitmap[levels];
        int[] buf = new int[w * h];
        for (int l = 0; l < levels; l++)
        {
            double f = (double)l / (levels - 1) * color.A / 255.0;
            for (int i = 0; i < buf.Length; i++)
            {
                int a = (int)(alpha[i] * f + 0.5);
                buf[i] = (a << 24) | ((color.R * a / 255) << 16) | ((color.G * a / 255) << 8) | (color.B * a / 255);
            }
            result[l] = WritePixels(buf, w, h, PixelFormat.Format32bppPArgb);
        }
        return result;
    }

    static void BlurRows(int[] a, int w, int h, int r)
    {
        int[] line = new int[w];
        int div = 2 * r + 1;
        for (int y = 0; y < h; y++)
        {
            int o = y * w, sum = 0;
            for (int x = 0; x <= r && x < w; x++) sum += a[o + x];
            for (int x = 0; x < w; x++)
            {
                line[x] = sum / div;
                int add = x + r + 1, remove = x - r;
                if (add < w) sum += a[o + add];
                if (remove >= 0) sum -= a[o + remove];
            }
            Array.Copy(line, 0, a, o, w);
        }
    }

    static void BlurColumns(int[] a, int w, int h, int r)
    {
        int[] line = new int[h];
        int div = 2 * r + 1;
        for (int x = 0; x < w; x++)
        {
            int sum = 0;
            for (int y = 0; y <= r && y < h; y++) sum += a[y * w + x];
            for (int y = 0; y < h; y++)
            {
                line[y] = sum / div;
                int add = y + r + 1, remove = y - r;
                if (add < h) sum += a[add * w + x];
                if (remove >= 0) sum -= a[remove * w + x];
            }
            for (int y = 0; y < h; y++) a[y * w + x] = line[y];
        }
    }

    static int Clamp255(double v)
    {
        return v < 0 ? 0 : v > 255 ? 255 : (int)v;
    }

    // Transforme un masque (0..1) en image : couleur donnée par ligne, flou optionnel.
    public static Bitmap MaskBitmap(float[] mask, int w, int h, Color top, Color bottom, double opacity, int blur)
    {
        int[] alpha = new int[w * h];
        for (int i = 0; i < alpha.Length; i++) alpha[i] = (int)(mask[i] * 255 * opacity + 0.5);
        if (blur > 0)
            for (int pass = 0; pass < 2; pass++) { BlurRows(alpha, w, h, blur); BlurColumns(alpha, w, h, blur); }

        int[] px = new int[w * h];
        for (int y = 0; y < h; y++)
        {
            Color c = Lerp(top, bottom, h > 1 ? (double)y / (h - 1) : 0);
            for (int x = 0; x < w; x++)
            {
                int a = Math.Min(255, alpha[y * w + x]);
                px[y * w + x] = (a << 24) | ((c.R * a / 255) << 16) | ((c.G * a / 255) << 8) | (c.B * a / 255);
            }
        }
        return WritePixels(px, w, h, PixelFormat.Format32bppPArgb);
    }

    public static int[] ReadPixels(Bitmap bmp)
    {
        var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        BitmapData data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int[] px = new int[bmp.Width * bmp.Height];
        Marshal.Copy(data.Scan0, px, 0, px.Length);
        bmp.UnlockBits(data);
        return px;
    }

    static Bitmap WritePixels(int[] px, int w, int h, PixelFormat format)
    {
        var bmp = new Bitmap(w, h, format);
        BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, format);
        Marshal.Copy(px, 0, data.Scan0, px.Length);
        bmp.UnlockBits(data);
        return bmp;
    }
}

// Appels Windows.
static class Native
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool ReleaseCapture();
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int processId);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);

    public static void EnableDpiAwareness()
    {
        try { SetProcessDPIAware(); } catch { }
    }

    // Coins arrondis et liseré assorti (Windows 11).
    public static void StyleWindow(IntPtr hwnd, Color border)
    {
        try
        {
            int round = 2;                                          // DWMWCP_ROUND
            DwmSetWindowAttribute(hwnd, 33, ref round, 4);          // DWMWA_WINDOW_CORNER_PREFERENCE
            int color = border.R | (border.G << 8) | (border.B << 16);
            DwmSetWindowAttribute(hwnd, 34, ref color, 4);          // DWMWA_BORDER_COLOR
        }
        catch { }
    }

    public static string ProcessPath(Process p)
    {
        IntPtr handle = IntPtr.Zero;
        try
        {
            handle = OpenProcess(0x1000, false, p.Id);              // PROCESS_QUERY_LIMITED_INFORMATION
            if (handle == IntPtr.Zero) return null;
            var name = new StringBuilder(1024);
            int size = name.Capacity;
            return QueryFullProcessImageName(handle, 0, name, ref size) ? name.ToString() : null;
        }
        catch { return null; }
        finally { if (handle != IntPtr.Zero) CloseHandle(handle); }
    }
}
