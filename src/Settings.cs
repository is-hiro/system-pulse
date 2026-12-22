using System;
using System.IO;
using System.Xml.Serialization;

namespace TrayVitals
{
    public sealed class Settings
    {
        private static readonly XmlSerializer Serializer = new XmlSerializer(typeof(Settings));
        private static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TrayVitals", "settings.xml");

        public bool WidgetVisible { get; set; }
        public int BackgroundOpacity { get; set; }
        public int Hue { get; set; }
        public int? WidgetX { get; set; }
        public int? WidgetY { get; set; }

        public Settings()
        {
            BackgroundOpacity = 84;
            Hue = 135;
        }

        internal static Settings Load()
        {
            try
            {
                using (var stream = File.OpenRead(FilePath))
                {
                    var settings = (Settings)Serializer.Deserialize(stream);
                    settings.BackgroundOpacity = Math.Max(0, Math.Min(100, settings.BackgroundOpacity));
                    settings.Hue = Math.Max(0, Math.Min(359, settings.Hue));
                    return settings;
                }
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException))
                    throw;
                return new Settings();
            }
        }

        internal void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                string temporaryPath = FilePath + ".tmp";
                using (var stream = File.Create(temporaryPath))
                    Serializer.Serialize(stream, this);
                if (File.Exists(FilePath))
                    File.Replace(temporaryPath, FilePath, null);
                else
                    File.Move(temporaryPath, FilePath);
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException))
                    throw;
                System.Diagnostics.Trace.WriteLine(ex);
            }
        }
    }
}
