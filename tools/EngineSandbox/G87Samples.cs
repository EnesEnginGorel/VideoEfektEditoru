using System;
using System.Collections.Generic;
using MyProject.Engine;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace MyProject.Tools
{
    // G87: motor hata/uyarı/özet örnekleri. İki sandbox bu listeyi kullanır: EngineSandbox değişiklikten ÖNCE alınan Türkçe dökümle
    // (G87_baseline.txt) karşılaştırır, PackUiSandbox aynı örnekleri arayüzün çeviri yardımcısıyla İngilizceye çevirir.
    internal static class G87Samples
    {
        /// <summary>Örneklerin ortak belgesi: video, ses, görüntü, iki klip, yazı, üretici, efektler, geçiş, işaret.</summary>
        public static string BaseDocument()
        {
            var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
            EditorSession s = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), new BuiltInEffectSource(), () => now, 42);
            s.Execute("setMedia", JObject.Parse("{\"path\":\"C:\\\\v\\\\klip.mp4\",\"fps\":\"30/1\",\"durationMs\":12000,\"width\":1920,\"height\":1080}"));
            s.Execute("addMedia", JObject.Parse("{\"path\":\"C:\\\\v\\\\muzik.wav\",\"kind\":\"audio\",\"durationMs\":30000}"));   // md_2
            s.Execute("addMedia", JObject.Parse("{\"path\":\"C:\\\\v\\\\logo.png\",\"kind\":\"image\",\"width\":400,\"height\":300}"));   // md_3
            s.Execute("trimClip", JObject.Parse("{\"id\":\"cl_1\",\"outMs\":5000}"));
            s.Execute("addClip", JObject.Parse("{\"media\":\"md_1\",\"startMs\":5000,\"inMs\":6000,\"outMs\":10000,\"track\":\"trk_v2\"}"));   // cl_2
            s.Execute("addClip", JObject.Parse("{\"media\":\"md_2\",\"startMs\":0,\"outMs\":10000}"));   // cl_3 ses
            s.Execute("addText", JObject.Parse("{\"text\":\"Merhaba dünya\",\"startMs\":1000,\"durationMs\":2000}"));
            s.Execute("addGenerator", JObject.Parse("{\"generator\":\"gradient\",\"startMs\":10000,\"durationMs\":2000}"));
            s.Execute("addEffect", JObject.Parse("{\"effect\":\"shake\",\"startMs\":1000,\"seed\":5}"));
            s.Execute("addEffect", JObject.Parse("{\"effect\":\"flash\",\"startMs\":2000,\"seed\":6}"));
            s.Execute("addTransition", JObject.Parse("{\"clipId\":\"cl_2\",\"type\":\"crossfade\",\"durationMs\":400}"));
            s.Execute("addMarker", JObject.Parse("{\"atMs\":3200,\"label\":\"vuruş\"}"));
            return s.Document.ToJson();
        }

        /// <summary>(ad, komut JSON'u ya da dizi). Çoğu bilerek hatalı; bir kısmı uyarı ve geçmiş özeti üretir.</summary>
        public static List<KeyValuePair<string, string>> Commands()
        {
            var list = new List<KeyValuePair<string, string>>();
            Action<string, string> c = (command, args) => list.Add(new KeyValuePair<string, string>(command + " " + args, "{\"command\":\"" + command + "\",\"args\":" + args + "}"));
            Action<string> raw = json => list.Add(new KeyValuePair<string, string>(json, json));

            // Genel: JSON, komut nesnesi, şema doğrulaması, Batch
            raw("{\"command\":");
            raw("5");
            raw("{\"komut\":1}");
            raw("{\"command\":5}");
            raw("{\"command\":\"addMarker\",\"args\":3}");
            raw("[]");
            raw("[{\"command\":\"addEfect\"}]");
            raw("[{\"command\":\"addMarker\",\"args\":{\"atMs\":1},\"as\":\"a\"},{\"command\":\"addMarker\",\"args\":{\"atMs\":2},\"as\":\"a\"}]");
            raw("[{\"command\":\"removeMarker\",\"args\":{\"id\":\"mk_1\"},\"as\":\"a\"}]");
            raw("[{\"command\":\"addMarker\",\"args\":{\"atMs\":1},\"as\":\"1\"}]");
            raw("[{\"command\":\"removeMarker\",\"args\":{\"id\":\"$yok\"},\"as\":\"a\"}]");
            raw("[{\"command\":\"addMarker\",\"args\":{\"atMs\":100}},{\"command\":\"addMarker\",\"args\":{\"atMs\":200}}]");
            c("addEfect", "{}");
            c("addEffect", "{\"effect\":\"shak\",\"startMs\":0}");
            c("addEffect", "{\"effect\":\"zzzzzzzz\",\"startMs\":0}");
            c("addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"params\":{\"amplitud\":20}}");
            c("addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"params\":{\"amplitude\":120}}");
            c("addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"params\":{\"amplitude\":\"cok\"}}");
            c("addEffect", "{\"effect\":\"shake\",\"strtMs\":0,\"startMs\":0}");
            c("addEffect", "{\"effect\":\"shake\"}");
            c("addEffect", "{\"effect\":\"shake\",\"startMs\":\"abc\"}");
            c("addEffect", "{\"effect\":\"shake\",\"startMs\":-5}");
            c("addEffect", "{\"effect\":\"flash\",\"startMs\":0,\"params\":{\"color\":\"kırmızı\"}}");
            c("addEffect", "{\"effect\":\"shake\",\"startMs\":99999}");
            c("addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"intensity\":5}");
            c("addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"mix\":2}");
            c("addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"envelope\":{\"curve\":\"zigzag\"}}");
            c("addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"envelope\":{\"curve\":\"bezier(2,0,1,1)\"}}");
            c("addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"envelope\":{\"attackMs\":0,\"holdMs\":0,\"decayMs\":0}}");
            c("addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"envelope\":{\"atackMs\":5}}");
            c("addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"envelope\":{\"attackMs\":-5}}");
            c("addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"clipId\":\"cl_9\"}");
            c("addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"trackId\":\"trk_9\"}");
            c("addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"blend\":\"mult\"}");
            c("addEffect", "{\"effect\":\"shake\",\"startMs\":1,\"untilEnd\":true}");
            c("addEffect", "{\"effect\":\"shake\",\"startMs\":\"beat:2\"}");
            c("addMarker", "{\"atMs\":\"beat:x\"}");
            c("addMarker", "{\"atMs\":\"bar:2\"}");

            // Efekt komutları
            c("removeItem", "{\"id\":\"fx_99\"}");
            c("removeItem", "{\"id\":\"trk_1\"}");
            c("setParam", "{\"id\":\"fx_2\",\"name\":\"amplitude\",\"value\":\"çok\"}");
            c("setParam", "{\"id\":\"fx_2\",\"name\":\"amplitud\",\"value\":3}");
            c("setParam", "{\"id\":\"fx_2\",\"name\":\"amplitude\",\"value\":1000.5}");
            c("setParam", "{\"id\":\"fx_2\",\"name\":\"amplitude\",\"value\":12.5}");
            c("setParam", "{\"id\":\"fx_99\",\"name\":\"amplitude\",\"value\":1}");
            c("setParam", "{\"id\":\"fx_3\",\"name\":\"cx\",\"value\":0.25}");
            c("setParam", "{\"id\":\"fx_3\",\"name\":\"color\",\"value\":\"#zz\"}");
            c("setItem", "{\"id\":\"fx_2\"}");
            c("setItem", "{\"id\":\"fx_2\",\"startMs\":99999}");
            c("setItem", "{\"id\":\"fx_2\",\"intensity\":3.9}");
            c("setItem", "{\"id\":\"fx_2\",\"startMs\":1500}");
            c("setItem", "{\"id\":\"cl_1\",\"intensity\":1}");
            c("applyStyle", "{\"id\":\"fx_2\",\"style\":\"yok\"}");
            c("applyStyle", "{\"id\":\"fx_2\",\"style\":\"Deprem\"}");
            c("randomizeParams", "{\"id\":\"fx_99\"}");
            c("randomizeParams", "{\"id\":\"fx_3\",\"seed\":3}");
            c("moveItem", "{\"id\":\"fx_2\",\"toIndex\":9}");
            c("moveItem", "{\"id\":\"fx_2\",\"toIndex\":1}");
            c("placePack", "{\"atMs\":0,\"items\":[{\"effect\":\"nope\",\"offsetMs\":0}]}");
            c("placePack", "{\"atMs\":50000,\"items\":[{\"effect\":\"shake\",\"offsetMs\":0}]}");
            c("placePack", "{\"atMs\":0,\"label\":\"Darbe\",\"items\":[{\"effect\":\"shake\",\"offsetMs\":0}]}");
            c("addMarker", "{\"atMs\":99999}");
            c("setMarker", "{\"id\":\"mk_9\",\"label\":\"a\"}");
            c("setMarker", "{\"id\":\"mk_1\",\"label\":\"\"}");
            c("removeMarker", "{\"id\":\"mk_9\"}");
            c("setMedia", "{\"path\":\"a.mp4\",\"fps\":\"abc\",\"durationMs\":5,\"width\":100,\"height\":100}");
            c("setMedia", "{\"path\":\"a.mp4\",\"fps\":\"30\",\"durationMs\":500,\"width\":1920,\"height\":1080}");

            // Zaman çizgisi
            c("addMedia", "{\"path\":\"C:\\\\v\\\\x.xyz\"}");
            c("addMedia", "{\"path\":\"C:\\\\v\\\\x.mp4\"}");
            c("addMedia", "{\"path\":\"C:\\\\v\\\\x.png\"}");
            c("addMedia", "{\"path\":\"C:\\\\v\\\\x.wav\",\"durationMs\":100,\"fps\":30}");
            c("addMedia", "{\"path\":\"C:\\\\v\\\\x_0001.png\",\"sequence\":true,\"durationMs\":100}");
            c("addClip", "{\"media\":\"md_9\",\"startMs\":0}");
            c("addClip", "{\"media\":\"md_1\",\"startMs\":0,\"track\":\"trk_9\"}");
            c("addClip", "{\"media\":\"md_1\",\"startMs\":0,\"track\":\"trk_1\"}");
            c("addClip", "{\"media\":\"md_1\",\"startMs\":2000,\"track\":\"trk_v2\"}");
            c("addClip", "{\"media\":\"md_1\",\"startMs\":20000,\"inMs\":5000,\"outMs\":100}");
            c("addClip", "{\"media\":\"md_1\",\"startMs\":20000,\"outMs\":99000}");
            c("addClip", "{\"media\":\"md_1\",\"startMs\":20000,\"durationMs\":100}");
            c("addClip", "{\"media\":\"md_3\",\"startMs\":20000,\"inMs\":100}");
            c("addClip", "{\"media\":\"md_2\",\"startMs\":0}");
            c("moveClip", "{\"id\":\"cl_9\",\"startMs\":0}");
            c("moveClip", "{\"id\":\"cl_2\",\"startMs\":1000}");
            c("moveClip", "{\"id\":\"cl_2\",\"startMs\":20000,\"track\":\"trk_1\"}");
            c("moveClip", "{\"id\":\"fx_2\",\"startMs\":0}");
            c("moveClip", "{\"id\":\"cl_2\",\"startMs\":5200}");
            c("trimClip", "{\"id\":\"cl_1\"}");
            c("trimClip", "{\"id\":\"cl_1\",\"outMs\":99000}");
            c("trimClip", "{\"id\":\"cl_1\",\"inMs\":6000}");
            c("trimClip", "{\"id\":\"cl_1\",\"durationMs\":500}");
            c("trimClip", "{\"id\":\"cl_1\",\"outMs\":200}");
            c("splitAt", "{\"id\":\"cl_1\",\"atMs\":9000}");
            c("splitAt", "{\"id\":\"cl_9\",\"atMs\":1}");
            c("splitAt", "{\"id\":\"cl_1\",\"atMs\":2000}");
            c("setClip", "{\"id\":\"cl_1\"}");
            c("setClip", "{\"id\":\"cl_1\",\"speed\":100}");
            c("setClip", "{\"id\":\"cl_1\",\"speed\":0.5}");
            c("setClip", "{\"id\":\"cl_1\",\"fadeInMs\":90000}");
            c("setClip", "{\"id\":\"cl_1\",\"blend\":\"mult\"}");
            c("setClip", "{\"id\":\"cl_3\",\"blend\":\"add\"}");
            c("setTransform", "{\"id\":\"cl_1\"}");
            c("setTransform", "{\"id\":\"cl_3\",\"x\":0.5}");
            c("setTransform", "{\"id\":\"tx_1\",\"flipH\":true}");
            c("setTransform", "{\"id\":\"cl_1\",\"crop\":{\"l\":0.9,\"r\":0.9}}");
            c("setTransform", "{\"id\":\"cl_1\",\"x\":9}");
            c("setCanvas", "{}");
            c("setCanvas", "{\"width\":1001,\"height\":1000}");
            c("setCanvas", "{\"width\":1000}");
            c("setCanvas", "{\"background\":\"mavi\"}");
            c("setCamera", "{}");
            c("setCamera", "{\"zoom\":99}");
            c("setMask", "{\"id\":\"cl_1\",\"mask\":{}}");
            c("setMask", "{\"id\":\"cl_1\",\"mask\":{\"type\":\"yuvarlak\"}}");
            c("setMask", "{\"id\":\"tx_1\",\"mask\":{\"type\":\"circle\"}}");
            c("setMask", "{\"id\":\"cl_1\",\"mask\":{\"type\":\"circle\",\"width\":99}}");
            c("setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.z\",\"tMs\":0,\"v\":1}");
            c("setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.x\",\"tMs\":90000,\"v\":1}");
            c("setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.x\",\"tMs\":0,\"v\":\"a\"}");
            c("setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.x\",\"tMs\":0,\"v\":99}");
            c("setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.x\",\"tMs\":0,\"v\":1,\"ease\":\"yok\"}");
            c("setKeyframe", "{\"id\":\"fx_3\",\"path\":\"params.shape\",\"tMs\":0,\"v\":1}");
            c("setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.x\",\"tMs\":1000,\"v\":0.2}");
            c("removeKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.x\",\"tMs\":0}");
            c("clearKeyframes", "{\"id\":\"cl_1\",\"path\":\"transform.x\"}");
            c("moveKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.x\",\"fromMs\":0,\"toMs\":5}");
            c("addText", "{\"text\":\"\",\"startMs\":0,\"durationMs\":500}");
            c("addText", "{\"text\":\"a\",\"startMs\":0,\"track\":\"trk_v2\",\"durationMs\":500}");
            c("addText", "{\"text\":\"a\",\"startMs\":1500,\"track\":\"trk_t1\",\"durationMs\":500}");
            c("addText", "{\"text\":\"a\",\"startMs\":0,\"style\":{\"font\":\"yok\"},\"durationMs\":500}");
            c("addText", "{\"text\":\"a\",\"startMs\":0,\"style\":{\"colr\":\"#fff\"},\"durationMs\":500}");
            c("addText", "{\"text\":\"a\",\"startMs\":0,\"style\":{\"size\":99},\"durationMs\":500}");
            c("addText", "{\"text\":\"a\",\"startMs\":0,\"style\":{\"color\":\"red\"},\"durationMs\":500}");
            c("addText", "{\"text\":\"a ☂ 中\",\"startMs\":20000,\"durationMs\":500}");
            c("setText", "{\"id\":\"cl_1\",\"text\":\"a\"}");
            c("setText", "{\"id\":\"tx_1\"}");
            c("setText", "{\"id\":\"tx_1\",\"text\":\"Yeni yazı\"}");
            c("setTextStyle", "{\"id\":\"tx_1\",\"style\":{}}");
            c("setTextStyle", "{\"id\":\"tx_9\",\"style\":{\"size\":0.1}}");
            c("splitWords", "{\"id\":\"cl_1\"}");
            c("importSrt", "{\"path\":\"C:\\\\yok\\\\a.srt\"}");
            c("groupItems", "{\"ids\":[\"fx_2\",\"fx_99\"]}");
            c("groupItems", "{\"ids\":[\"fx_2\"]}");
            c("groupItems", "{\"ids\":[\"fx_2\",\"fx_3\"],\"label\":\"g\"}");
            c("ungroup", "{\"id\":\"gr_9\"}");
            c("addTrack", "{\"kind\":\"resim\"}");
            c("moveTrack", "{\"id\":\"trk_9\",\"toIndex\":0}");
            c("moveTrack", "{\"id\":\"trk_1\",\"toIndex\":99}");
            c("setTrack", "{\"id\":\"trk_1\"}");
            c("setTrack", "{\"id\":\"trk_1\",\"volume\":1}");
            c("setTrack", "{\"id\":\"trk_9\",\"muted\":true}");
            raw("[{\"command\":\"setTrack\",\"args\":{\"id\":\"trk_v2\",\"locked\":true}},{\"command\":\"moveClip\",\"args\":{\"id\":\"cl_2\",\"startMs\":20000}}]");
            raw("[{\"command\":\"setTrack\",\"args\":{\"id\":\"trk_1\",\"locked\":true}},{\"command\":\"removeItem\",\"args\":{\"id\":\"fx_2\"}}]");
            raw("[{\"command\":\"setTrack\",\"args\":{\"id\":\"trk_1\",\"locked\":true}},{\"command\":\"addEffect\",\"args\":{\"effect\":\"shake\",\"startMs\":0}}]");
            c("setPlatform", "{\"platform\":\"yok\"}");
            c("setPlatform", "{\"platform\":\"tiktok\",\"fit\":\"fill\"}");

            // Katman, modülatör, klip zamanı, üretici, geçiş
            c("duplicateClip", "{\"id\":\"cl_9\"}");
            c("setModulator", "{\"id\":\"fx_2\",\"target\":\"yok\",\"source\":\"lfo\",\"amount\":1}");
            c("setModulator", "{\"id\":\"fx_2\",\"target\":\"intensity\",\"source\":\"beat\",\"amount\":1}");
            c("setModulator", "{\"id\":\"fx_2\",\"target\":\"intensity\",\"source\":\"lfoo\",\"amount\":1}");
            c("setModulator", "{\"id\":\"fx_2\",\"target\":\"intensity\",\"source\":\"lfo\",\"amount\":9}");
            c("removeModulator", "{\"id\":\"fx_2\",\"target\":\"intensity\"}");
            c("freezeFrame", "{\"id\":\"cl_9\",\"atMs\":0,\"durationMs\":500}");
            c("freezeFrame", "{\"id\":\"cl_1\",\"atMs\":9000,\"durationMs\":500}");
            c("freezeFrame", "{\"id\":\"cl_3\",\"atMs\":100,\"durationMs\":500}");
            c("freezeFrame", "{\"id\":\"cl_1\",\"atMs\":2000,\"durationMs\":500}");
            c("freezeFrame", "{\"id\":\"cl_1\",\"atMs\":2000,\"durationMs\":500,\"ripple\":false}");
            c("setSpeedRamp", "{\"id\":\"cl_1\",\"ramp\":\"yok\"}");
            c("setSpeedRamp", "{\"id\":\"cl_1\",\"ramp\":\"montage\"}");
            c("setSpeedRamp", "{\"id\":\"cl_1\",\"remove\":true}");
            c("setReverse", "{\"id\":\"cl_3\",\"reverse\":true}");
            c("setReverse", "{\"id\":\"cl_1\",\"reverse\":true}");
            c("addGenerator", "{\"generator\":\"gradyan\",\"startMs\":0}");
            c("addGenerator", "{\"generator\":\"gradient\",\"startMs\":0,\"params\":{\"yok\":1}}");
            c("addGenerator", "{\"generator\":\"gradient\",\"startMs\":0,\"track\":\"trk_1\"}");
            c("addGenerator", "{\"generator\":\"particles\",\"startMs\":20000,\"durationMs\":1000}");
            c("setGenerator", "{\"id\":\"cl_1\",\"generator\":\"gradient\"}");
            c("trimClip", "{\"id\":\"cl_4\",\"outMs\":500}");
            c("splitAt", "{\"id\":\"cl_4\",\"atMs\":11000}");
            c("setClip", "{\"id\":\"cl_4\",\"speed\":2}");
            c("setItem", "{\"id\":\"fx_1\",\"intensity\":0.5}");
            c("setParam", "{\"id\":\"fx_1\",\"name\":\"yok\",\"value\":1}");
            c("addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"clipId\":\"cl_3\"}");
            c("addTransition", "{\"clipId\":\"cl_1\",\"type\":\"crossfade\",\"durationMs\":400}");
            c("addTransition", "{\"clipId\":\"cl_2\",\"type\":\"crossfade\",\"durationMs\":400}");
            c("addTransition", "{\"clipId\":\"cl_9\",\"type\":\"crossfade\"}");
            c("addTransition", "{\"clipId\":\"cl_2\",\"type\":\"crosfade\"}");
            c("addTransition", "{\"clipId\":\"cl_2\",\"type\":\"wipe\",\"durationMs\":9000}");
            c("setTransition", "{\"id\":\"tr_9\",\"durationMs\":400}");
            c("setTransition", "{\"id\":\"tr_1\"}");
            c("setTransition", "{\"id\":\"tr_1\",\"align\":\"orta\"}");
            c("setTransition", "{\"id\":\"tr_1\",\"params\":{\"yok\":1}}");
            c("removeTransition", "{\"id\":\"tr_9\"}");
            c("removeItem", "{\"id\":\"cl_2\"}");

            // Niyet, ses efekti, müzik
            c("placeOnBeats", "{\"effect\":\"shake\"}");
            c("alignToBeats", "{\"ids\":[\"fx_2\"]}");
            c("cutSilences", "{}");
            c("snapCutsToBeats", "{}");
            c("placeTransitionsOnBeats", "{\"type\":\"crossfade\"}");
            c("placeSfxOnCuts", "{\"kind\":\"whoosh\"}");
            c("placeSfxOnCuts", "{\"kind\":\"yok\"}");
            c("hitFrame", "{\"atMs\":99999}");
            c("hitFrame", "{\"atMs\":1000,\"label\":\"Bang\"}");
            c("punchIn", "{\"id\":\"cl_9\"}");
            c("addSfx", "{\"kind\":\"yok\",\"atMs\":0}");
            c("addSfx", "{\"kind\":\"whoosh\",\"atMs\":0,\"params\":{\"yok\":1}}");
            c("addSfx", "{\"kind\":\"whoosh\",\"atMs\":0,\"params\":{\"durationMs\":999999}}");
            c("addSfx", "{\"kind\":\"whoosh\",\"atMs\":0,\"track\":\"trk_1\"}");
            c("addMusic", "{\"style\":\"yok\"}");
            c("addMusic", "{\"style\":\"phonk\",\"params\":{\"bpm\":999}}");
            return list;
        }

        /// <summary>Belge yükleme hataları (arayüzde "Aç" ile görülebilir).</summary>
        public static List<string> Documents(string good)
        {
            var list = new List<string> { "{ \"schemaVersion\": 2, ", "{}", "[]", "{\"schemaVersion\":9}", "{\"schemaVersion\":\"a\"}" };
            Action<string, string> broke = (from, to) => { if (good.Contains(from)) list.Add(good.Replace(from, to)); else list.Add("EŞLEŞMEDİ: " + from); };
            broke("\"fps\": \"30/1\"", "\"fps\": \"abc\"");
            broke("\"kind\": \"effects\"", "\"kind\": \"ses\"");
            broke("\"kind\": \"video\"", "\"kind\": \"resim\"");
            broke("\"id\": \"fx_2\"", "\"id\": \"fx_1\"");
            broke("\"id\": \"fx_2\"", "\"id\": \"zz\"");
            broke("\"startMs\": 2000", "\"startMs\": -1");
            broke("\"startMs\": 2000", "\"startMs\": \"a\"");
            broke("\"effect\": \"flash\"", "\"effect\": \"yok\"");
            broke("\"media\": \"md_2\"", "\"media\": \"md_9\"");
            broke("\"tracks\":", "\"trackz\":");
            broke("\"canvas\": {", "\"canvas\": 3, \"x\": {");
            broke("\"markers\": [", "\"markers\": 3, \"y\": [");
            return list;
        }
    }
}
