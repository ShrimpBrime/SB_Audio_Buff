using System;
using System.Windows.Forms;

namespace SBAB
{
    internal sealed partial class MainForm
    {
        private const string ProfileBackupFilter = "SB Audio Buff profile backup (*.sbabprofiles)|*.sbabprofiles|Text files (*.txt)|*.txt";

        private void ExportProfiles()
        {
            using (var dialog = new SaveFileDialog { Title = "Export saved audio profiles",
                Filter = ProfileBackupFilter, DefaultExt = "sbabprofiles", AddExtension = true,
                FileName = "SBAB_Profiles_" + DateTime.Now.ToString("yyyyMMdd") + ".sbabprofiles", OverwritePrompt = true })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    profiles.Export(dialog.FileName);
                    status.Text = "Saved all custom EQ profiles to " + System.IO.Path.GetFileName(dialog.FileName) + ".";
                }
                catch (Exception error) { ShowProblem(error); }
            }
        }

        private void ImportProfiles()
        {
            using (var dialog = new OpenFileDialog { Title = "Import saved audio profiles",
                Filter = ProfileBackupFilter, CheckFileExists = true, Multiselect = false })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var result = profiles.Import(dialog.FileName);
                    if (result.Added > 0) ReloadProfiles(result.FirstAdded);
                    status.Text = string.Format("Imported {0} profile(s); skipped {1} existing name(s). Nothing applied.",
                        result.Added, result.Skipped);
                }
                catch (Exception error)
                {
                    MessageBox.Show(this, "No profiles imported.\n\n" + error.Message,
                        "Profile import", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }
    }
}
