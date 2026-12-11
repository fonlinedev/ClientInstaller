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

        private static string? FindFallout2DefaultPath()
        {
            string[] paths =
            {
                @"C:\Program Files (x86)\Steam\steamapps\common\Fallout 2",
                @"C:\Program Files\Steam\steamapps\common\Fallout 2",                
                @"C:\GOG Games\Fallout 2",
                @"C:\Program Files (x86)\GOG Galaxy\Games\Fallout 2",
                @"C:\Interplay\Fallout2"                
            };

            return paths.FirstOrDefault(HasMasterAndCritterDat);
        }

        private static string? PromptForFallout2Folder(string? initialPath)
        {
            MessageBox.Show(
                "Original Fallout 2 could not be automatically detected. Please select your Fallout 2 folder containing both 'master.dat' and 'critter.dat'.",
                "Fallout 2 Files Required",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);

            using FolderBrowserDialog dialog = new FolderBrowserDialog();
            dialog.Description = "Select your Fallout 2 folder (must contain master.dat and critter.dat):";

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
                    $"'{selected}' does not contain both 'master.dat' and 'critter.dat'. Extraction cannot proceed without original Fallout 2 files.",
                    "Missing Fallout 2 Files",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return null;
            }

            return selected;
        }

        private void button1_Click(object sender, EventArgs e)
        {
            button1.Enabled = false;

            // 1. Locate and validate original Fallout 2 folder (master.dat + critter.dat)
            string? fallout2Path = FindFallout2FromRegistry() ?? FindFallout2DefaultPath();
            if (fallout2Path == null)
            {
                fallout2Path = PromptForFallout2Folder(@"C:\Program Files (x86)\Steam\steamapps\common\Fallout 2");
                if (fallout2Path == null)
                {
                    button1.Enabled = true;
                    return;
                }
            }

            // Hard safeguard: do not allow extraction if master.dat or critter.dat is missing
            if (!HasMasterAndCritterDat(fallout2Path))
            {
                MessageBox.Show(
                    "Both 'master.dat' and 'critter.dat' from original Fallout 2 are required before extracting client files.",
                    "Missing Required Files",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                button1.Enabled = true;
                return;
            }

            // 2. Select target installation directory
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
                Directory.CreateDirectory(targetDirectory);

                // 3. Copy master.dat and critter.dat into the target client directory
                label3.Text = "Copying master.dat...";
                Application.DoEvents();
                File.Copy(
                    Path.Combine(fallout2Path, "master.dat"),
                    Path.Combine(targetDirectory, "master.dat"),
                    true);

                label3.Text = "Copying critter.dat...";
                Application.DoEvents();
                File.Copy(
                    Path.Combine(fallout2Path, "critter.dat"),
                    Path.Combine(targetDirectory, "critter.dat"),
                    true);

                // 4. Extract embedded payload.zip into the same target directory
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

                label3.Text = "Completed.";
                MessageBox.Show(
                    "Installation completed successfully! 'master.dat', 'critter.dat', and all client files are ready.",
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
    }
}