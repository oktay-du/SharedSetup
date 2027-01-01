using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedSetup;

// Translate data, never execute or copy a legacy script, plug-in or command registry.
internal static class SuiteProfiles
{
    const string Settings="qwen4-stack/suite-settings.json";
    const string Mode="qwen4-stack/suite-runtime-mode.json";
    const string Measured="qwen4-stack/verified-qwen-task-profiles.json";
    internal static readonly string[] Keys=[Settings,Mode,Measured,"config/pair-models.ini",
        "models/llm/qwen4-35b-a3b/models.ini","models/llm/qwen4-35b-a3b/models-lu.ini","models/llm/qwen4-35b-a3b/models-omp.ini"];

    static string? Text(JsonNode? n)=>n is JsonValue x && x.TryGetValue<string>(out var s)?s:null;
    static int Number(JsonNode? n)=>n is JsonValue x && x.TryGetValue<int>(out int i)?i:-1;
    static bool Flag(JsonNode? n)=>n is JsonValue x&&x.TryGetValue<bool>(out var b)&&b;
    static string Decode(byte[] raw)=>new UTF8Encoding(false,true).GetString(raw).TrimStart('\uFEFF');
    static JsonObject Object(byte[] raw)=>JsonNode.Parse(Decode(raw),documentOptions:new(){MaxDepth=24}) as JsonObject??throw new InvalidDataException("Expected an object");
    static byte[] Encode(JsonObject obj)=>JsonSerializer.SerializeToUtf8Bytes(obj,new JsonSerializerOptions{WriteIndented=true});

    internal static JsonObject Upgrade(JsonObject old,JsonObject defaults){
        int schema=old.ContainsKey("schema")?Number(old["schema"]):0;
        if(schema is not (0 or 1)||Number(defaults["schema"])!=1)throw new InvalidDataException("Unknown settings schema");
        JsonNode? Read(string key,string section,string field)=>old[key]??
            (schema==0&&old[section] is JsonObject nested?nested[field]:null);
        void Choice(string key,params string[] allowed){
            string? value=Text(Read(key,"routing",key));
            if(value!=null && allowed.Contains(value))defaults[key]=value;
        }
        Choice("ui_language","de","en","tr","ar","fa");
        Choice("theme","system","dark","light");
        Choice("density","comfortable","compact");
        Choice("forced_colors","system","force");
        Choice("reduced_motion","system","reduce","allow");
        Choice("mode_switch_policy","manual","automatic");
        if(old["font_scale"] is JsonValue scale && scale.TryGetValue<double>(out var value)&&value is >=0.85 and <=1.35)
            defaults["font_scale"]=value;
        int timeout=Number(Read("qwen4_idle_seconds","qwen4","idle_seconds"));
        if(timeout is >0 and <=86400)defaults["qwen4_idle_seconds"]=timeout;
        if(Read("dynamic_devices","routing","dynamic_devices") is JsonValue devices && devices.TryGetValue<bool>(out var auto))
            defaults["dynamic_devices"]=auto;
        if(old["keyboard_shortcuts"] is JsonObject keys){
            var shortcuts=new JsonObject();
            foreach(var p in keys)
                if(System.Text.RegularExpressions.Regex.IsMatch(p.Key,@"^alt\+[a-z]$") &&
                    Text(p.Value) is "Chat Qwen4" or "Fix" or "Programs" or "Stack" or "Tags")
                    shortcuts[p.Key]=Text(p.Value);
            if(shortcuts.Count!=0)defaults["keyboard_shortcuts"]=shortcuts;
        }
        foreach(var k in new[]{"confirm_gpu_actions","confirm_program_control","warn_open_processes","audit_log"})
            if(Flag(old[k]))defaults[k]=true;
        return defaults;
    }
    static readonly HashSet<string> Params=new(("batch-size cache-ram cache-type-k cache-type-v cpu-moe ctx-size device fit flash-attn "+
        "jinja lazy-mode load-mode lora min-p mmproj mmproj-device mmproj-offload model moe-cache-cpu-share moe-cache-mib n-gpu-layers "+
        "n-gpu-layers-draft override-tensor parallel presence-penalty reasoning-budget reasoning-format repeat-penalty spec-draft-device "+
        "spec-draft-model spec-draft-n-max spec-draft-n-ubatch spec-draft-type-k spec-draft-type-v spec-ngram-mod-n-match spec-ngram-mod-n-max "+
        "spec-type split-mode temp threads threads-batch top-k top-p ubatch-size model-draft").Split(' '));
    static bool Flat(string? s)=>s!=null&&s.Length is >0 and <=512 && !s.Any(char.IsControl);
    static bool ValidRow(string source,JsonObject row){
        if(!row.ContainsKey("model")||row.Count>60)return false;
        foreach(var p in row){
            if(!Params.Contains(p.Key)||p.Value is not JsonValue||!Flat(p.Value.ToString()))return false;
            if(p.Key is not ("model" or "lora" or "mmproj" or "spec-draft-model" or "model-draft"))continue;
            var path=Text(p.Value);
            if(path==null||!Path.IsPathFullyQualified(path))return false;
            var full=Path.GetFullPath(path);
            if(!full.StartsWith(Path.Combine(source,"models")+"\\",StringComparison.OrdinalIgnoreCase)||
                !full.EndsWith(".gguf",StringComparison.OrdinalIgnoreCase)||full[3..].Contains(':'))return false;
            if(!File.Exists(full))return false;
            Safe.Plain(full);
        }
        return true;
    }
    static byte[] MeasuredData(JsonObject input,string source,List<string> notes){
        if(Number(input["schema"])!=1||input["entries"] is not JsonObject rows||rows.Count>256)
            throw new InvalidDataException("Unknown measured profile schema");
        var kept=new JsonObject();
        foreach(var pair in rows){
            if(!Flat(pair.Key)||pair.Key.IndexOfAny(['[',']'])>=0||pair.Value is not JsonObject item||
                item["profile"] is not JsonObject row||!Flag(item["solo"])||
                Text(item["model"]) is not ("qwen4-35b-a3b-iq2s" or "qwen4-vision")||!ValidRow(source,row))continue;
            var entry=new JsonObject();
            foreach(var k in new[]{"case_id","model","scope","auto","solo","peak_vram_MiB","min_free_ram_GiB"})
                if(item[k] is JsonValue v&&Flat(v.ToString()))entry[k]=v.DeepClone();
            entry["profile"]=row.DeepClone();
            entry["source"]="local import";
            kept[pair.Key]=entry;
        }
        notes.Add($"Measured profiles with local assets: {kept.Count}/{rows.Count}. Unavailable profiles stay in the original folder.");
        if(kept.Count==0)throw new InvalidDataException("No matching models");
        return Encode(new JsonObject{["schema"]=1,["entries"]=kept,["manual_only"]=true,["source"]="local import"});
    }
    internal static byte[]? ConvertFile(string key,byte[] raw,Package package,string src,List<string> notes){
        if(key==Settings)return Encode(Upgrade(Object(raw),Object(package.ProfileBytes(key))));
        if(key==Mode){
            string? mode=Text(Object(raw)["mode"]);
            if(mode is not ("omp" or "lu"))throw new InvalidDataException("Unknown mode");
            notes.Add("Selected mode: "+mode);
            return Encode(new JsonObject{["mode"]=mode,["source"]="SharedSetup",["notice"]="",["changed"]=""});
        }
        if(key==Measured)return MeasuredData(Object(raw),src,notes);
        // Leave the shipped preset intact when only BOMs or line endings differ.
        if(Decode(raw).ReplaceLineEndings()!=Decode(package.ProfileBytes(key)).ReplaceLineEndings())
            throw new InvalidDataException("Custom preset requires review");
        return null;
    }
}
