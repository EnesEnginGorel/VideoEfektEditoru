using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace MyProject.Engine
{
    public sealed class ProjectFileException : Exception
    {
        public List<EngineError> Errors { get; private set; }

        public ProjectFileException(string message, List<EngineError> errors) : base(message)
        {
            Errors = errors ?? new List<EngineError>();
        }
    }

    /// <summary>
    /// Atomik kayıt: önce yan dosyaya yaz, geri okuyup doğrula, sonra hedefin yerine koy.
    /// Yarım ya da bozuk dosya ASLA hedefte kalmaz (elektrik kesilse bile ya eski ya yeni dosya vardır).
    /// </summary>
    public static class ProjectFile
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        /// <summary>Başarısızlıkta <see cref="ProjectFileException"/> fırlatır; hedef dosya değişmez, .tmp silinir.</summary>
        public static void Save(string path, ProjectDocument doc)
        {
            string tmp = path + ".tmp";
            string dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            try
            {
                string json = doc.ToJson();
                File.WriteAllText(tmp, json, Utf8NoBom);

                // Geri oku ve ayrıştır: bozuk bir şeyi hedefe koymayalım
                ProjectLoadResult check = ProjectDocument.Parse(File.ReadAllText(tmp, Utf8NoBom));
                if (!check.Success)
                    throw new ProjectFileException("Proje kaydedilemedi: yazılan dosya doğrulamadan geçmedi. " + string.Join("; ", check.Errors.Select(e => e.ToString())), check.Errors);

                if (File.Exists(path)) File.Replace(tmp, path, path + ".bak");
                else File.Move(tmp, path);
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (IOException) { }
                throw;
            }
        }

        public static ProjectLoadResult Load(string path)
        {
            if (!File.Exists(path))
            {
                var missing = new ProjectLoadResult();
                missing.Errors.Add(new EngineError(ErrorCodes.NotFound, Msg.T("engine.project.projectFileNotFound", "Proje dosyası bulunamadı: {0}", path), Msg.T("engine.project.checkThePath", "yolu kontrol edin"), "path"));
                return missing;
            }
            string text;
            try { text = File.ReadAllText(path, Utf8NoBom); }
            catch (IOException ex)
            {
                var failed = new ProjectLoadResult();
                failed.Errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.project.couldNotReadTheProjectFile", "Proje dosyası okunamadı: {0}", ex.Message), Msg.T("engine.project.makeSureTheFileIsNot", "dosyanın başka bir programda açık olmadığından emin olun"), "path"));
                return failed;
            }
            return ProjectDocument.Parse(text);
        }
    }
}
