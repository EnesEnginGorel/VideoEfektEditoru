using System;
using System.Collections.Generic;

namespace MyProject.Effects
{
    /// <summary>Efekt/preset biçimi hatalıysa (Parse gibi istisna fırlatan çağrılarda) atılır; mesaj anlaşılır Türkçedir.</summary>
    public sealed class EffectFormatException : Exception
    {
        public IReadOnlyList<string> Errors { get; private set; }

        public EffectFormatException(IReadOnlyList<string> errors)
            : base(string.Join(Environment.NewLine, errors))
        {
            Errors = errors;
        }
    }
}
