using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MyProject.Effects;

namespace MyProject.Engine.Render
{
    /// <summary>
    /// Bir klasördeki *.sksl dosyalarını kullanıcı efekti olarak sunar ("user/&lt;code&gt;"); veritabanı gerekmez (vfxcli için).
    /// Ayrıştırılamayan dosya atlanır ve <see cref="LoadErrors"/>'a "dosya: hata" olarak yazılır.
    /// </summary>
    public sealed class DirectoryEffectSource : IEffectSource
    {
        private readonly UserEffectSource _inner;

        public List<string> LoadErrors { get; } = new List<string>();

        public DirectoryEffectSource(string directory)
        {
            var descriptors = new List<EffectDescriptor>();
            if (!Directory.Exists(directory))
            {
                LoadErrors.Add(directory + ": klasör bulunamadı");
            }
            else
            {
                foreach (string file in Directory.GetFiles(directory, "*.sksl").OrderBy(f => f, StringComparer.Ordinal))
                {
                    string text;
                    try { text = File.ReadAllText(file, new UTF8Encoding(false)); }
                    catch (IOException ex) { LoadErrors.Add(Path.GetFileName(file) + ": okunamadı: " + ex.Message); continue; }

                    DescriptorResult r = EffectDescriptor.Parse(text);
                    if (!r.Success) { LoadErrors.Add(Path.GetFileName(file) + ": " + string.Join(" | ", r.Errors)); continue; }
                    descriptors.Add(r.Descriptor);
                }
            }
            _inner = new UserEffectSource(descriptors);
        }

        public EffectDescriptor Resolve(string effectRef) { return _inner.Resolve(effectRef); }

        public IReadOnlyList<string> Codes { get { return _inner.Codes; } }
    }
}
