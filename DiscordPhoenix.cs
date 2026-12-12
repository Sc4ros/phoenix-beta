// Lanceur "Discord Phoenix"
//  1. Verifie que Phoenix est installe (dossier phoenix-<version> avec Discord.exe).
//  2. Sinon, propose de l'installer avec l'installeur officiel de Discord
//     (updater_bootstrap.exe --distribution phoenix), qui telecharge depuis les serveurs de Discord.
//  3. Force la distribution Phoenix puis lance Discord via le lanceur officiel,
//     pour suivre les mises a jour.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

static class DiscordPhoenix
{
    const string Title = "Discord Phoenix";

    static string Root
    {
        get
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Discord");
        }
    }

    static bool PhoenixInstalled()
    {
        if (!Directory.Exists(Root)) return false;
        return Directory.GetDirectories(Root, "phoenix-*")
            .Any(dir => File.Exists(Path.Combine(dir, "Discord.exe")));
    }

    [STAThread]
    static void Main()
    {
        string launcher = Path.Combine(Root, "Discord.exe");
        string bootstrap = Path.Combine(Root, "updater_bootstrap.exe");

        // Discord n'est pas installe du tout : on renvoie vers le site officiel.
        if (!File.Exists(launcher) || !File.Exists(bootstrap))
        {
            var r = MessageBox.Show(
                "Discord n'est pas installé sur ce PC.\n\nOuvrir la page de téléchargement officielle ?",
                Title, MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (r == DialogResult.Yes)
                Process.Start(new ProcessStartInfo("https://discord.com/download") { UseShellExecute = true });
            return;
        }

        if (!PhoenixInstalled())
        {
            var r = MessageBox.Show(
                "Phoenix n'est pas encore installé sur ce PC.\n\n" +
                "L'installer maintenant avec l'installeur officiel de Discord ?",
                Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;

            int code;
            try
            {
                var p = Process.Start(new ProcessStartInfo(bootstrap)
                {
                    Arguments = "--distribution phoenix \"" + Root + "\" stable",
                    WorkingDirectory = Root,
                    UseShellExecute = false
                });
                p.WaitForExit();
                code = p.ExitCode;
            }
            catch (Exception e)
            {
                MessageBox.Show("Impossible de lancer l'installeur de Discord :\n" + e.Message,
                    Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (!PhoenixInstalled())
            {
                MessageBox.Show(
                    "L'installation de Phoenix n'a pas abouti (code " + code + ").\n\n" +
                    "Phoenix n'est peut-être pas encore disponible pour ce PC ou ce compte.",
                    Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }

        try
        {
            File.WriteAllText(Path.Combine(Root, "launcher_settings.toml"),
                "distribution = \"phoenix\"\n", new UTF8Encoding(false));
        }
        catch (Exception e)
        {
            MessageBox.Show("Impossible d'activer Phoenix :\n" + e.Message,
                Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        Process.Start(new ProcessStartInfo(launcher) { WorkingDirectory = Root, UseShellExecute = true });
    }
}
