using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>Hata kodları SABİT listedir; LLM ve araçlar kodu okuyup karar verir, Message insan içindir.</summary>
    public static class ErrorCodes
    {
        public const string InvalidJson = "INVALID_JSON";
        public const string SchemaVersion = "SCHEMA_VERSION";
        public const string UnknownCommand = "UNKNOWN_COMMAND";
        public const string UnknownArg = "UNKNOWN_ARG";
        public const string MissingArg = "MISSING_ARG";
        public const string BadType = "BAD_TYPE";
        public const string OutOfRange = "OUT_OF_RANGE";
        public const string InvalidValue = "INVALID_VALUE";
        public const string UnknownEffect = "UNKNOWN_EFFECT";
        public const string UnknownParam = "UNKNOWN_PARAM";
        public const string InvalidColor = "INVALID_COLOR";
        public const string NotFound = "NOT_FOUND";
        public const string BatchFailed = "BATCH_FAILED";
        public const string CompileError = "COMPILE_ERROR";
        public const string NoMedia = "NO_MEDIA";
        public const string Cancelled = "CANCELLED";
        public const string RenderFailed = "RENDER_FAILED";
    }

    /// <summary>Makinece okunur hata: ne yanlış (Message) + nasıl düzelir (Hint) + nerede (Path).</summary>
    public sealed class EngineError
    {
        public string Code { get; set; }
        public string Message { get; set; }
        public string Hint { get; set; }
        /// <summary>Hatalı yer: "args.params.amplitude", "batch[2].args.startMs".</summary>
        public string Path { get; set; }

        public EngineError() { }

        public EngineError(string code, string message, string hint, string path)
        {
            Code = code;
            Message = message;
            Hint = hint;
            Path = path;
        }

        public JObject ToJObject()
        {
            var o = new JObject { ["code"] = Code, ["message"] = Message };
            if (Hint != null) o["hint"] = Hint;
            if (Path != null) o["path"] = Path;
            return o;
        }

        public override string ToString()
        {
            return Code + (Path != null ? " @ " + Path : "") + ": " + Message + (Hint != null ? " (" + Hint + ")" : "");
        }
    }
}
