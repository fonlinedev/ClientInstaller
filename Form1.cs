namespace ClientInstaller
{
    using System;
    using System.IO;
    using System.IO.Compression;
    using System.Linq;
    using System.Windows.Forms;
    using Microsoft.Win32;

    public partial class Form1 : Form
    {
        public Form1()
        {
            InitializeComponent();
        }

        private static bool HasMasterAndCritterDat(string folderPath)
        {
            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            {
                return false;
            }

            // Case-insensitive on Windows: matches MASTER.DAT/master.dat and CRITTER.DAT/critter.dat
            string masterPath = Path.Combine(folderPath, "master.dat");
            string critterPath = Path.Combine(folderPath, "critter.dat");

            return File.Exists(masterPath) && File.Exists(critterPath);
        }

        private static string? FindFallout1FromRegistry()
        {
            string[] registryKeys =
            {
                @"SOFTWARE\WOW6432Node\Interplay\Fallout",
                @"SOFTWARE\Interplay\Fallout"
            };

            foreach (string regKey in registryKeys)
            {
                using RegistryKey? key = Registry.LocalMachine.OpenSubKey(regKey);
                if (key == null)
                {
                    continue;
                }

                string? rawPath = (key.GetValue("Installed Path") ?? key.GetValue("Path"))?.ToString();
                if (!string.IsNullOrWhiteSpace(rawPath) && HasMasterAndCritterDat(rawPath))
                {
                    return rawPath;
                }
            }

            return null;
        }

        private static string? FindFallout2FromRegistry()
        {
            string[] registryKeys =
            {
                @"SOFTWARE\WOW6432Node\Interplay\Fallout2",
                @"SOFTWARE\Interplay\Fallout2"
            };

            foreach (string regKey in registryKeys)
            {
                using RegistryKey? key = Registry.LocalMachine.OpenSubKey(regKey);
                if (key == null)
                {
                    continue;
                }

                string? rawPath = (key.GetValue("Installed Path") ?? key.GetValue("Path"))?.ToString();
                if (!string.IsNullOrWhiteSpace(rawPath) && HasMasterAndCritterDat(rawPath))
                {
                    return rawPath;
                }
            }

            return null;
        }

        private static string? FindFallout1DefaultPath()
        {
            string[] paths =
            {
                @"C:\Program Files (x86)\Steam\steamapps\common\Fallout",
                @"C:\Program Files\Steam\steamapps\common\Fallout",
                @"C:\GOG Games\Fallout",
                @"C:\Program Files (x86)\GOG Galaxy\Games\Fallout"
            };

            return paths.FirstOrDefault(HasMasterAndCritterDat);
        }

        private static string? FindFallout2DefaultPath()
        {
            string[] paths =
            {
                @"C:\Program Files (x86)\Steam\steamapps\common\Fallout 2",
                @"C:\Program Files\Steam\steamapps\common\Fallout 2",
                @"C:\GOG Games\Fallout 2",
                @"C:\Program Files (x86)\GOG Galaxy\Games\Fallout 2"
            };

            return paths.FirstOrDefault(HasMasterAndCritterDat);
        }

        private static string? PromptForGameFolder(string gameTitle, string? initialPath)
        {
            MessageBox.Show(
                $"{gameTitle} could not be automatically verified. Please select the {gameTitle} folder containing both 'master.dat' and 'critter.dat'.",
                $"{gameTitle} Required",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);

            using FolderBrowserDialog dialog = new FolderBrowserDialog();
            dialog.Description = $"Select {gameTitle} folder (must contain master.dat and critter.dat):";

            if (!string.IsNullOrWhiteSpace(initialPath) && Directory.Exists(initialPath))
            {
                dialog.SelectedPath = initialPath;
            }

            if (dialog.ShowDialog() != DialogResult.OK)
            {
                return null;
            }

            string selected = dialog.SelectedPath;
            if (!HasMasterAndCritterDat(selected))
            {
                MessageBox.Show(
                    $"'{selected}' does not contain both 'master.dat' and 'critter.dat'. Both Fallout 1 and Fallout 2 are required.",
                    $"Invalid {gameTitle} Folder",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return null;
            }

            return selected;
        }

        private static void WriteDataFiles2239Cfg(string targetDirectory, string fallout1Path, string fallout2Path)
        {
            Directory.CreateDirectory(targetDirectory);
            string cfgPath = Path.Combine(targetDirectory, "DataFiles2238.cfg");

            string[] lines =
            {
                fallout1Path.Trim(),
                fallout2Path.Trim()
            };

            File.WriteAllLines(cfgPath, lines);
        }

        private void button1_Click(object sender, EventArgs e)
        {
            button1.Enabled = false;

            // 1. Resolve and validate Fallout 1 (required)
            string? fallout1Path = FindFallout1FromRegistry() ?? FindFallout1DefaultPath();
            if (fallout1Path == null)
            {
                fallout1Path = PromptForGameFolder("Fallout 1", @"C:\Program Files (x86)\Steam\steamapps\common\Fallout");
                if (fallout1Path == null)
                {
                    button1.Enabled = true;
                    return;
                }
            }

            // 2. Resolve and validate Fallout 2 (required)
            string? fallout2Path = FindFallout2FromRegistry() ?? FindFallout2DefaultPath();
            if (fallout2Path == null)
            {
                fallout2Path = PromptForGameFolder("Fallout 2", @"C:\Program Files (x86)\Steam\steamapps\common\Fallout 2");
                if (fallout2Path == null)
                {
                    button1.Enabled = true;
                    return;
                }
            }

            // Final safeguard: both game paths must be present and valid
            if (!HasMasterAndCritterDat(fallout1Path) || !HasMasterAndCritterDat(fallout2Path))
            {
                MessageBox.Show(
                    "Both Fallout 1 and Fallout 2 folders containing 'master.dat' and 'critter.dat' are required.",
                    "Missing Game Files",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                button1.Enabled = true;
                return;
            }

            // 3. Select target installation directory
            using FolderBrowserDialog targetDialog = new FolderBrowserDialog();
            targetDialog.Description = "Select the folder where you want to install the client files.";

            if (targetDialog.ShowDialog() != DialogResult.OK)
            {
                button1.Enabled = true;
                return;
            }

            string targetDirectory = targetDialog.SelectedPath;

            try
            {
                // 4. Extract embedded payload.zip
                System.Reflection.Assembly assembly = System.Reflection.Assembly.GetExecutingAssembly();
                string? resourceName = assembly.GetManifestResourceNames()
                    .FirstOrDefault(r => r.EndsWith("payload.zip", StringComparison.OrdinalIgnoreCase));

                if (resourceName != null)
                {
                    using Stream? resourceStream = assembly.GetManifestResourceStream(resourceName);
                    if (resourceStream == null)
                    {
                        MessageBox.Show("Failed to open embedded 'payload.zip' stream.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        button1.Enabled = true;
                        return;
                    }

                    using ZipArchive archive = new ZipArchive(resourceStream, ZipArchiveMode.Read);
                    int totalEntries = archive.Entries.Count;
                    int currentEntry = 0;

                    progressBar2.Minimum = 0;
                    progressBar2.Maximum = totalEntries;
                    progressBar2.Value = 0;

                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        string destinationPath = Path.Combine(targetDirectory, entry.FullName);
                        string? directoryName = Path.GetDirectoryName(destinationPath);

                        if (!string.IsNullOrEmpty(directoryName) && !Directory.Exists(directoryName))
                        {
                            Directory.CreateDirectory(directoryName);
                        }

                        if (!string.IsNullOrEmpty(entry.Name))
                        {
                            entry.ExtractToFile(destinationPath, true);
                        }

                        currentEntry++;
                        int percentComplete = totalEntries > 0 ? (int)((double)currentEntry / totalEntries * 100) : 100;

                        progressBar2.Value = currentEntry;
                        label3.Text = $"Extracting... {percentComplete}% ({currentEntry}/{totalEntries} files)";
                        Application.DoEvents();
                    }
                }
                else
                {
                    MessageBox.Show(
                        "Could not find embedded 'payload.zip'. Make sure its Build Action is set to Embedded Resource.",
                        "Error",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    button1.Enabled = true;
                    return;
                }

                // 5. Write datafiles2239.cfg with both Fallout 1 and Fallout 2 paths
                label3.Text = "Writing datafiles2239.cfg...";
                WriteDataFiles2239Cfg(targetDirectory, fallout1Path, fallout2Path);

                label3.Text = "Completed.";
                MessageBox.Show(
                    "Installation completed successfully! Both Fallout 1 and Fallout 2 paths were written to 'datafiles2239.cfg'.",
                    "Success",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"An error occurred during installation: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                button1.Enabled = true;
            }
        }

        private void label2_Click(object sender, EventArgs e)
        {

        }
    }
}