using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace FinancialApplication
{
    // Saves and loads the list of transactions as a json file
    // It lives in the same folder as the settings (see AppSettings.dataFolder)
    public static class TransactionStore
    {
        private static readonly JsonSerializerOptions options = new JsonSerializerOptions { WriteIndented = true };

        private static string filePath => Path.Combine(AppSettings.dataFolder, "transactions.json");

        // Returns null if nothing was saved yet (first launch)
        public static List<Transaction>? Load()
        {
            if (!File.Exists(filePath))
            {
                return null;
            }

            try
            {
                return JsonSerializer.Deserialize<List<Transaction>>(File.ReadAllText(filePath), options) ?? new List<Transaction>();
            }
            catch
            {
                // Keep the broken file around instead of overwriting it, and start empty
                try
                {
                    File.Copy(filePath, Path.Combine(AppSettings.dataFolder, "transactions.broken.json"), true);
                }
                catch
                {
                }

                return new List<Transaction>();
            }
        }

        public static void Save(List<Transaction> transactions)
        {
            try
            {
                Directory.CreateDirectory(AppSettings.dataFolder);
                File.WriteAllText(filePath, JsonSerializer.Serialize(transactions, options));
            }
            catch
            {
                // Not being able to save shouldn't crash the app
                // Maybe...
            }
        }
    }
}
