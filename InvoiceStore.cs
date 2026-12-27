using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace FinancialApplication
{
    // Saves and loads the list of invoices as a json file
    // Same idea as TransactionStore, it lives in the same folder (see AppSettings.dataFolder)
    public static class InvoiceStore
    {
        private static readonly JsonSerializerOptions options = new JsonSerializerOptions { WriteIndented = true };

        private static string filePath => Path.Combine(AppSettings.dataFolder, "invoices.json");

        // Returns null if nothing was saved yet (first launch)
        public static List<Invoice>? Load()
        {
            if (!File.Exists(filePath))
            {
                return null;
            }

            try
            {
                return JsonSerializer.Deserialize<List<Invoice>>(File.ReadAllText(filePath), options) ?? new List<Invoice>();
            }
            catch
            {
                // Keep the broken file around instead of overwriting it, and start empty
                try
                {
                    File.Copy(filePath, Path.Combine(AppSettings.dataFolder, "invoices.broken.json"), true);
                }
                catch
                {
                }

                return new List<Invoice>();
            }
        }

        public static void Save(List<Invoice> invoices)
        {
            try
            {
                Directory.CreateDirectory(AppSettings.dataFolder);
                File.WriteAllText(filePath, JsonSerializer.Serialize(invoices, options));
            }
            catch
            {
                // Not being able to save shouldn't crash the app
                // I hope
            }
        }
    }
}
