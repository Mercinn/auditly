using System;
using System.IO;
using System.Text.Json;

namespace FinancialApplication
{
    // Holds the settings that should stick around between launches (praying this works)
    // Saved as a small json file in the user's AppData folder
    public class AppSettings
    {
        public string companyName { get; set; } = "Your Company";
        public bool darkMode { get; set; } = false;

        // Where Export CSV saves the file, empty means the Desktop
        public string exportFolder { get; set; } = "";

        // Everything the app saves (settings and transactions) goes in this folder
        public static string dataFolder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Auditly");

        private static string filePath => Path.Combine(dataFolder, "settings.json");

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(filePath))
                {
                    return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(filePath)) ?? new AppSettings();
                }
            }
            catch
            {
                //just start with the defaults if the file SOMEHOW is broken
            }

            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
                File.WriteAllText(filePath, JsonSerializer.Serialize(this));
            }
            catch
            {
                // Not being able to save settings shouldn't crash the app
                // I think it wont crash the app...
            }
        }
    }
}
