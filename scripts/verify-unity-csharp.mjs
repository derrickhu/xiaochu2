#!/usr/bin/env node
/**
 * Compile-check ALL Unity C# scripts against Tuanjie 2022.3.62t16's real managed assemblies
 * (both WeixinMiniGame target & Editor/Tests target) AND execute all NUnit EditMode tests
 * (golden formula vectors, v1-v10 save migrations, backend protocol, board & battle logic).
 */
import fs from 'node:fs';
import path from 'node:path';
import { execFileSync } from 'node:child_process';

const root = process.cwd();
const tuanjieRoot = '/Applications/Tuanjie/Tuanjie.app/Contents';
const dotnet = path.join(tuanjieRoot, 'PlaybackEngines/WeixinMiniGameSupport/BuildTools/DotNetWithWasm/dotnet');
const cscDll = path.join(tuanjieRoot, 'PlaybackEngines/WeixinMiniGameSupport/BuildTools/DotNetWithWasm/sdk/8.0.100/Roslyn/bincore/csc.dll');
const net8RefDir = path.join(tuanjieRoot, 'PlaybackEngines/WeixinMiniGameSupport/BuildTools/DotNetWithWasm/packs/Microsoft.NETCore.App.Ref/8.0.0-rtm.23504.8/ref/net8.0');
const wxManagedDir = path.join(tuanjieRoot, 'PlaybackEngines/WeixinMiniGameSupport/Managed');
const editorManagedDir = path.join(tuanjieRoot, 'Managed/UnityEngine');
const uguiDll = path.join(tuanjieRoot, 'Resources/PackageManager/ProjectTemplates/libcache/cn.tuanjie.template.2d-7.0.4/ScriptAssemblies/UnityEngine.UI.dll');
const newtonsoftTgz = path.join(tuanjieRoot, 'Resources/PackageManager/Editor/com.unity.nuget.newtonsoft-json-3.2.1.tgz');
const nunitTgz = path.join(tuanjieRoot, 'Resources/PackageManager/Editor/com.unity.ext.nunit-1.0.6.tgz');

const workDir = path.join(root, 'tmp', 'unity_verify');
fs.rmSync(workDir, { recursive: true, force: true });
fs.mkdirSync(workDir, { recursive: true });

// Extract Newtonsoft.Json.dll & nunit.framework.dll from Tuanjie's built-in packages
execFileSync('tar', ['-xzf', newtonsoftTgz, '-C', workDir, 'package/Runtime/Newtonsoft.Json.dll']);
execFileSync('tar', ['-xzf', nunitTgz, '-C', workDir, 'package/net35/unity-custom/nunit.framework.dll']);
const newtonsoftDll = path.join(workDir, 'package/Runtime/Newtonsoft.Json.dll');
const nunitDll = path.join(workDir, 'package/net35/unity-custom/nunit.framework.dll');

function listCs(dir) {
  const out = [];
  if (!fs.existsSync(dir)) return out;
  const walk = (d) => {
    for (const e of fs.readdirSync(d, { withFileTypes: true })) {
      const abs = path.join(d, e.name);
      if (e.isDirectory()) walk(abs);
      else if (e.name.endsWith('.cs')) out.push(abs);
    }
  };
  walk(dir);
  return out.sort();
}

function listDlls(dir) {
  return fs.readdirSync(dir)
    .filter((f) => f.endsWith('.dll'))
    .map((f) => path.join(dir, f));
}

const allRuntimeCs = listCs(path.join(root, 'unity/Assets/Scripts'))
  .filter((f) => !f.includes(`${path.sep}Editor${path.sep}`));
const allEditorCs = listCs(path.join(root, 'unity/Assets/Scripts/Editor'));
const allTestCs = listCs(path.join(root, 'unity/Assets/Tests/EditMode'));

// Resolve unified UPM package com.gp.publish-sdk directly from unity/Packages/manifest.json
const manifestPath = path.join(root, 'unity/Packages/manifest.json');
const manifestJson = JSON.parse(fs.readFileSync(manifestPath, 'utf8'));
const publishSdkSpec = manifestJson.dependencies?.['com.gp.publish-sdk'];
if (!publishSdkSpec || !publishSdkSpec.startsWith('file:')) {
  console.error('[verify] Missing local UPM dependency "com.gp.publish-sdk" in unity/Packages/manifest.json');
  process.exit(1);
}
const publishSdkRoot = path.resolve(path.dirname(manifestPath), publishSdkSpec.slice('file:'.length));
const publishSdkRuntimeDir = path.join(publishSdkRoot, 'Runtime');
const publishSdkWeChatDir = path.join(publishSdkRuntimeDir, 'WeChat');
const publishSdkCoreCs = listCs(publishSdkRuntimeDir)
  .filter((f) => !f.startsWith(publishSdkWeChatDir + path.sep));
const publishSdkWeChatCs = listCs(publishSdkWeChatDir);
if (publishSdkCoreCs.length === 0) {
  console.error(`[verify] com.gp.publish-sdk Runtime has no .cs files at ${publishSdkRuntimeDir}`);
  process.exit(1);
}

function compileAssembly(name, outPath, sources, refs, defines, target = 'library') {
  const rspPath = path.join(workDir, `${name}.rsp`);
  const lines = [
    '-nologo',
    '-nostdlib+',
    `-target:${target}`,
    '-langversion:9.0',
    '-nowarn:CS0618,CS1701,CS1702',
    `-out:${outPath}`,
    `-define:${defines.join(';')}`,
    ...refs.map((r) => `-r:${r}`),
    ...sources,
  ];
  fs.writeFileSync(rspPath, lines.join('\n') + '\n', 'utf8');
  try {
    const output = execFileSync(dotnet, [cscDll, `@${rspPath}`], { encoding: 'utf8', stdio: 'pipe' });
    if (output.trim()) console.log(output.trim());
    console.log(`[compile] OK ${name} (${sources.length} files, target=${defines.join(',')})`);
  } catch (err) {
    console.error(`[compile] FAIL ${name}`);
    console.error(err.stdout || '');
    console.error(err.stderr || '');
    process.exit(1);
  }
}

const netRefs = listDlls(net8RefDir);

// 1. Compile WeChat SDK Runtime (Wx.dll) + com.gp.publish-sdk (Gp.PublishSdk + Gp.PublishSdk.WeChat) + PetTower.Runtime for WeixinMiniGame target!
const wxPkgRuntimeDir = path.join(root, 'unity/Packages/com.qq.weixin.minigame/Runtime');
const wxRuntimeRefs = [...netRefs, ...listDlls(wxManagedDir), uguiDll, newtonsoftDll];
const wxDefines = ['UNITY_2022_3', 'UNITY_WEIXINMINIGAME', 'UNITY_WEBGL', 'NET_STANDARD_2_1'];
let wxSdkDll = null;
const wxPluginDlls = [];
if (fs.existsSync(wxPkgRuntimeDir)) {
  for (const f of ['wx-runtime.dll', 'LitJson.dll', 'wx-perf.dll', 'Unity.FontABTool.dll']) {
    const p = path.join(wxPkgRuntimeDir, 'Plugins', f);
    if (fs.existsSync(p)) wxPluginDlls.push(p);
  }
  const wxSdkCs = listCs(wxPkgRuntimeDir);
  wxSdkDll = path.join(workDir, 'Wx.dll');
  compileAssembly(
    'Wx.WeixinMiniGameSDK',
    wxSdkDll,
    wxSdkCs,
    [...wxRuntimeRefs, ...wxPluginDlls],
    wxDefines,
  );
  wxRuntimeRefs.push(...wxPluginDlls, wxSdkDll);
  wxDefines.push('WECHAT_WASM_SDK');
}

// Compile Gp.PublishSdk WITHOUT Newtonsoft.Json or Wx (proves zero external dependency!)
const publishSdkWxDll = path.join(workDir, 'Gp.PublishSdk.Weixin.dll');
compileAssembly(
  'Gp.PublishSdk.WeixinMiniGame',
  publishSdkWxDll,
  publishSdkCoreCs,
  [...netRefs, ...listDlls(wxManagedDir), uguiDll],
  wxDefines,
);
if (wxSdkDll && publishSdkWeChatCs.length > 0) {
  const publishSdkWxDriverDll = path.join(workDir, 'Gp.PublishSdk.WeChat.dll');
  compileAssembly(
    'Gp.PublishSdk.WeChat',
    publishSdkWxDriverDll,
    publishSdkWeChatCs,
    [...netRefs, ...listDlls(wxManagedDir), uguiDll, ...wxPluginDlls, wxSdkDll, publishSdkWxDll],
    wxDefines,
  );
}

const wxDllOut = path.join(workDir, 'PetTower.Runtime.Weixin.dll');
compileAssembly(
  'PetTower.Runtime.WeixinMiniGame',
  wxDllOut,
  allRuntimeCs,
  [...wxRuntimeRefs, publishSdkWxDll],
  wxDefines,
);

// 1b. Compile Gp.PublishSdk + PetTower.Runtime for DouyinMiniGame (WebGL, ZERO WeChat SDK / Wx.dll!)
const dyDefines = ['UNITY_2022_3', 'DOUYIN_MINIGAME', 'UNITY_WEBGL', 'NET_STANDARD_2_1'];
const dyBaseRefs = [...netRefs, ...listDlls(wxManagedDir), uguiDll];
const publishSdkDyDll = path.join(workDir, 'Gp.PublishSdk.Douyin.dll');
compileAssembly(
  'Gp.PublishSdk.DouyinMiniGame',
  publishSdkDyDll,
  publishSdkCoreCs,
  dyBaseRefs,
  dyDefines,
);
const dyDllOut = path.join(workDir, 'PetTower.Runtime.Douyin.dll');
compileAssembly(
  'PetTower.Runtime.DouyinMiniGame',
  dyDllOut,
  allRuntimeCs,
  [...dyBaseRefs, newtonsoftDll, publishSdkDyDll],
  dyDefines,
);

// 2. Compile Gp.PublishSdk + PetTower.Runtime + Editor + Tests for Unity Editor target
const editorBaseRefs = [...netRefs, ...listDlls(editorManagedDir), uguiDll];
const publishSdkEditorDll = path.join(workDir, 'Gp.PublishSdk.Editor.dll');
compileAssembly(
  'Gp.PublishSdk.Editor',
  publishSdkEditorDll,
  publishSdkCoreCs,
  editorBaseRefs,
  ['UNITY_2022_3', 'UNITY_EDITOR', 'UNITY_EDITOR_OSX', 'NET_STANDARD_2_1'],
);

const editorRuntimeOut = path.join(workDir, 'PetTower.Runtime.Editor.dll');
const editorRefs = [...editorBaseRefs, newtonsoftDll, publishSdkEditorDll];
compileAssembly(
  'PetTower.Runtime.Editor',
  editorRuntimeOut,
  allRuntimeCs,
  editorRefs,
  ['UNITY_2022_3', 'UNITY_EDITOR', 'UNITY_EDITOR_OSX', 'NET_STANDARD_2_1'],
);

const editorToolsOut = path.join(workDir, 'PetTower.Editor.dll');
compileAssembly(
  'PetTower.Editor',
  editorToolsOut,
  allEditorCs,
  [...editorRefs, editorRuntimeOut],
  ['UNITY_2022_3', 'UNITY_EDITOR', 'UNITY_EDITOR_OSX', 'NET_STANDARD_2_1'],
);

const editorTestsOut = path.join(workDir, 'PetTower.Tests.EditMode.dll');
compileAssembly(
  'PetTower.Tests.EditMode',
  editorTestsOut,
  allTestCs,
  [...editorRefs, editorRuntimeOut, nunitDll],
  ['UNITY_2022_3', 'UNITY_EDITOR', 'UNITY_INCLUDE_TESTS', 'NET_STANDARD_2_1'],
);

// 3. Build & Execute real NUnit tests via Tuanjie's bundled .NET 8 runtime
//    (pure logic + Data + Backend + Gameplay tests with minimal UnityEngine + net8 NUnit shim)
const runDir = path.join(workDir, 'test_run');
fs.mkdirSync(runDir, { recursive: true });
fs.copyFileSync(newtonsoftDll, path.join(runDir, 'Newtonsoft.Json.dll'));

const nunitShimCs = path.join(workDir, 'NUnitNet8Shim.cs');
fs.writeFileSync(nunitShimCs, `
using System;
using System.Collections;
using System.Collections.Generic;
namespace NUnit.Framework
{
    [AttributeUsage(AttributeTargets.Method)] public sealed class TestAttribute : Attribute {}
    [AttributeUsage(AttributeTargets.Method)] public sealed class SetUpAttribute : Attribute {}
    [AttributeUsage(AttributeTargets.Method)] public sealed class OneTimeSetUpAttribute : Attribute {}
    public sealed class AssertionException : Exception { public AssertionException(string m) : base(m) {} }
    public static class Assert
    {
        public static void AreEqual(object expected, object actual, string msg = null)
        {
            if (!Equals(expected, actual)) throw new AssertionException($"{msg ?? "AreEqual"} expected=<{expected}> actual=<{actual}>");
        }
        public static void AreEqual(double expected, double actual, double delta, string msg = null)
        {
            if (Math.Abs(expected - actual) > delta) throw new AssertionException($"{msg ?? "AreEqual"} expected=<{expected}> actual=<{actual}> delta={delta}");
        }
        public static void IsTrue(bool cond, string msg = null) { if (!cond) throw new AssertionException(msg ?? "Expected true"); }
        public static void IsFalse(bool cond, string msg = null) { if (cond) throw new AssertionException(msg ?? "Expected false"); }
        public static void IsNotNull(object obj, string msg = null) { if (obj == null) throw new AssertionException(msg ?? "Expected not null"); }
        public static void NotNull(object obj, string msg = null) => IsNotNull(obj, msg);
        public static void Greater(int a, int b, string msg = null) { if (!(a > b)) throw new AssertionException($"{msg ?? "Greater"} {a} <= {b}"); }
        public static void Greater(long a, long b, string msg = null) { if (!(a > b)) throw new AssertionException($"{msg ?? "Greater"} {a} <= {b}"); }
        public static void Greater(double a, double b, string msg = null) { if (!(a > b)) throw new AssertionException($"{msg ?? "Greater"} {a} <= {b}"); }
        public static void GreaterOrEqual(int a, int b, string msg = null) { if (!(a >= b)) throw new AssertionException($"{msg ?? "GreaterOrEqual"} {a} < {b}"); }
        public static void GreaterOrEqual(long a, long b, string msg = null) { if (!(a >= b)) throw new AssertionException($"{msg ?? "GreaterOrEqual"} {a} < {b}"); }
        public static void GreaterOrEqual(double a, double b, string msg = null) { if (!(a >= b)) throw new AssertionException($"{msg ?? "GreaterOrEqual"} {a} < {b}"); }
        public static void Contains(object expected, ICollection actual, string msg = null)
        {
            foreach (var x in actual) if (Equals(x, expected)) return;
            throw new AssertionException($"{msg ?? "Contains"} missing <{expected}>");
        }
    }
    public static class CollectionAssert
    {
        public static void AreEqual(IEnumerable expected, IEnumerable actual, string msg = null)
        {
            var e1 = expected.GetEnumerator();
            var e2 = actual.GetEnumerator();
            int idx = 0;
            while (true)
            {
                bool m1 = e1.MoveNext(), m2 = e2.MoveNext();
                if (m1 != m2) throw new AssertionException($"{msg ?? "CollectionAssert"} length mismatch at {idx}");
                if (!m1) return;
                if (!Equals(e1.Current, e2.Current)) throw new AssertionException($"{msg ?? "CollectionAssert"} diff at [{idx}] expected=<{e1.Current}> actual=<{e2.Current}>");
                idx++;
            }
        }
    }
}
`, 'utf8');

const stubCs = path.join(workDir, 'UnityTestStub.cs');
fs.writeFileSync(stubCs, `
using System;
using System.Collections;
using System.Collections.Generic;
namespace UnityEngine
{
    public static class Debug
    {
        public static void Log(object msg) {}
        public static void LogWarning(object msg) {}
        public static void LogError(object msg) { Console.Error.WriteLine(msg); }
    }
    public enum LogType { Error, Assert, Warning, Log, Exception }
    public static class Application
    {
        public delegate void LogCallback(string condition, string stackTrace, LogType type);
        public static event LogCallback logMessageReceived;
        public static bool isPlaying => false;
        public static bool isEditor => true;
        public static bool isBatchMode => true;
        public static string unityVersion => "2022.3.62t16";
        public static string version => "2.0.0";
        public static RuntimePlatform platform => RuntimePlatform.OSXEditor;
        public static NetworkReachability internetReachability => NetworkReachability.ReachableViaLocalAreaNetwork;
        public static string dataPath => "";
    }
    public enum RuntimePlatform { OSXEditor }
    public enum NetworkReachability { NotReachable, ReachableViaCarrierDataNetwork, ReachableViaLocalAreaNetwork }
    public static class SystemInfo { public static string deviceModel => "Mac"; public static string deviceName => "Mac"; public static string operatingSystem => "macOS"; }
    public static class Screen { public static int width => 1080; public static int height => 1920; }
    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float w, float h) { this.x = x; this.y = y; this.width = w; this.height = h; }
    }
    public static class Mathf
    {
        public static int CeilToInt(float f) => (int)Math.Ceiling(f);
        public static int Max(int a, int b) => Math.Max(a, b);
        public static float Max(float a, float b) => Math.Max(a, b);
        public static float Min(float a, float b) => Math.Min(a, b);
        public static int Clamp(int v, int min, int max) => Math.Max(min, Math.Min(max, v));
        public static float Clamp(float v, float min, float max) => Math.Max(min, Math.Min(max, v));
        public static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
    }
    public static class Time
    {
        public static float deltaTime => 1f / 60f;
        public static float unscaledDeltaTime => 1f / 60f;
        public static float unscaledTime => 0f;
        public static float realtimeSinceStartup => 0f;
        public static float timeScale = 1f;
    }
    public static class GUIUtility
    {
        public static string systemCopyBuffer = "";
    }
    public static class JsonUtility
    {
        public static string ToJson(object obj) => Newtonsoft.Json.JsonConvert.SerializeObject(obj);
        public static T FromJson<T>(string json) => Newtonsoft.Json.JsonConvert.DeserializeObject<T>(json);
    }
    public sealed class WaitForSeconds { public WaitForSeconds(float s) {} }
    public sealed class WaitForSecondsRealtime { public WaitForSecondsRealtime(float s) {} }
    public static class PlayerPrefs
    {
        private static readonly Dictionary<string, string> Store = new Dictionary<string, string>();
        public static bool HasKey(string k) => Store.ContainsKey(k);
        public static string GetString(string k, string def = "") => Store.TryGetValue(k, out var v) ? v : def;
        public static void SetString(string k, string v) => Store[k] = v;
        public static void DeleteKey(string k) => Store.Remove(k);
        public static void Save() {}
    }
    public class Object {}
    public class Component : Object {}
    public class Behaviour : Component {}
    public class MonoBehaviour : Behaviour
    {
        public Coroutine StartCoroutine(IEnumerator r) => null;
        public void StopCoroutine(Coroutine c) {}
        public static void DontDestroyOnLoad(Object o) {}
    }
    public class Transform : Component { public void SetParent(Transform p, bool w = true) {} }
    public class GameObject : Object
    {
        public GameObject(string n = "") {}
        public T AddComponent<T>() where T : new() => new T();
        public Transform transform => new Transform();
    }
    public class Coroutine {}
    public class TextAsset : Object { public string text => ""; }
    public static class Resources { public static T Load<T>(string p) where T : class => null; }
    public class AudioClip : Object { public float length => 1f; }
    public static class AudioListener { public static bool pause; }
    public class AudioSource : Behaviour
    {
        public bool loop, playOnAwake, mute, isPlaying;
        public float volume;
        public float pitch = 1f;
        public AudioClip clip;
        public void Play() {}
        public void Stop() {}
        public void Pause() {}
        public void UnPause() {}
        public void PlayOneShot(AudioClip c, float v) {}
    }
    public class Sprite : Object {}
    public class Texture2D : Object {}
    public class Font : Object {}
    namespace Networking
    {
        public class UploadHandlerRaw { public UploadHandlerRaw(byte[] b) {} }
        public class DownloadHandlerBuffer { public string text => ""; }
        public class UnityWebRequest : IDisposable
        {
            public const string kHttpVerbPOST = "POST";
            public enum Result { Success }
            public UploadHandlerRaw uploadHandler;
            public DownloadHandlerBuffer downloadHandler;
            public int timeout;
            public long responseCode;
            public Result result;
            public string error;
            public UnityWebRequest(string u, string m) {}
            public void SetRequestHeader(string k, string v) {}
            public object SendWebRequest() => null;
            public void Dispose() {}
        }
    }
}
`, 'utf8');

const runnerCs = path.join(workDir, 'NUnitMiniRunner.cs');
fs.writeFileSync(runnerCs, `
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security;
using System.Text;
using NUnit.Framework;

public static class NUnitMiniRunner
{
    public static int Main(string[] args)
    {
        int passed = 0, failed = 0;
        var cases = new List<(string Suite, string Name, bool Passed, double Seconds, string Message)>();
        var totalSw = Stopwatch.StartNew();
        var asm = Assembly.GetExecutingAssembly();
        var types = asm.GetTypes()
            .Where(t => t.Namespace == "PetTower.Tests" && t.IsClass && !t.IsAbstract)
            .OrderBy(t => t.Name);

        foreach (var t in types)
        {
            var inst = Activator.CreateInstance(t);
            var oneTime = t.GetMethods().FirstOrDefault(m => m.GetCustomAttribute<OneTimeSetUpAttribute>() != null);
            var setUp = t.GetMethods().FirstOrDefault(m => m.GetCustomAttribute<SetUpAttribute>() != null);
            var tests = t.GetMethods()
                .Where(m => m.GetCustomAttribute<TestAttribute>() != null)
                .OrderBy(m => m.Name);

            oneTime?.Invoke(inst, null);
            foreach (var m in tests)
            {
                var sw = Stopwatch.StartNew();
                try
                {
                    setUp?.Invoke(inst, null);
                    m.Invoke(inst, null);
                    sw.Stop();
                    Console.WriteLine($"  [PASS] {t.Name}.{m.Name}");
                    passed++;
                    cases.Add((t.Name, m.Name, true, sw.Elapsed.TotalSeconds, null));
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    var inner = ex.InnerException ?? ex;
                    Console.Error.WriteLine($"  [FAIL] {t.Name}.{m.Name}: {inner.Message}\\n{inner.StackTrace}");
                    failed++;
                    cases.Add((t.Name, m.Name, false, sw.Elapsed.TotalSeconds, inner.Message));
                }
            }
        }
        totalSw.Stop();
        int total = passed + failed;
        Console.WriteLine($"\\n[NUnit] Total={total} Passed={passed} Failed={failed}");

        string xmlOut = args != null && args.Length > 0 ? args[0] : null;
        if (!string.IsNullOrWhiteSpace(xmlOut))
        {
            var dir = Path.GetDirectoryName(xmlOut);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            string runResult = failed == 0 ? "Passed" : "Failed";
            sb.AppendLine("<?xml version=\\"1.0\\" encoding=\\"utf-8\\"?>");
            sb.AppendLine($"<test-run id=\\"0\\" name=\\"PetTower.HeadlessTests\\" testcasecount=\\"{total}\\" result=\\"{runResult}\\" total=\\"{total}\\" passed=\\"{passed}\\" failed=\\"{failed}\\" inconclusive=\\"0\\" skipped=\\"0\\" duration=\\"{totalSw.Elapsed.TotalSeconds:0.000}\\" end-time=\\"{DateTime.UtcNow:O}\\">");
            sb.AppendLine($"  <test-suite type=\\"Assembly\\" name=\\"PetTower.HeadlessTests\\" testcasecount=\\"{total}\\" result=\\"{runResult}\\" total=\\"{total}\\" passed=\\"{passed}\\" failed=\\"{failed}\\">");
            foreach (var c in cases)
            {
                string fullName = SecurityElement.Escape($"{c.Suite}.{c.Name}");
                string name = SecurityElement.Escape(c.Name);
                string res = c.Passed ? "Passed" : "Failed";
                if (c.Passed)
                {
                    sb.AppendLine($"    <test-case name=\\"{name}\\" fullname=\\"{fullName}\\" result=\\"{res}\\" duration=\\"{c.Seconds:0.000}\\" />");
                }
                else
                {
                    string msg = SecurityElement.Escape(c.Message ?? "Assertion failed");
                    sb.AppendLine($"    <test-case name=\\"{name}\\" fullname=\\"{fullName}\\" result=\\"{res}\\" duration=\\"{c.Seconds:0.000}\\"><failure><message>{msg}</message></failure></test-case>");
                }
            }
            sb.AppendLine("  </test-suite>");
            sb.AppendLine("</test-run>");
            File.WriteAllText(xmlOut, sb.ToString(), new UTF8Encoding(false));
            Console.WriteLine($"[NUnit] Wrote NUnit3 XML -> {xmlOut}");
        }
        return failed == 0 ? 0 : 1;
    }
}
`, 'utf8');

// Pure non-MonoBehaviour-UI sources for headless NUnit execution (includes real com.gp.publish-sdk Runtime, excluding Unity uGUI Runtime/UI views!)
const headlessRuntimeCs = [
  ...publishSdkCoreCs.filter((f) => !f.replace(/\\/g, '/').includes('/Runtime/UI/')),
  ...listCs(path.join(root, 'unity/Assets/Scripts/Data')),
  ...listCs(path.join(root, 'unity/Assets/Scripts/Backend')),
  ...listCs(path.join(root, 'unity/Assets/Scripts/Gameplay')),
  path.join(root, 'unity/Assets/Scripts/Core/AssetLoadScheduler.cs'),
  path.join(root, 'unity/Assets/Scripts/Core/ActorAnimSheetCatalog.cs'),
  path.join(root, 'unity/Assets/Scripts/Core/LivingRigCatalog.cs'),
  path.join(root, 'unity/Assets/Scripts/Core/LivingRigMath.cs'),
  path.join(root, 'unity/Assets/Scripts/Core/PlatformService.cs'),
  path.join(root, 'unity/Assets/Scripts/Core/GameCoroutineRunner.cs'),
  path.join(root, 'unity/Assets/Scripts/Core/PetVoiceCatalog.cs'),
  path.join(root, 'unity/Assets/Scripts/Core/AudioManager.cs'),
  path.join(root, 'unity/Assets/Scripts/Core/CombatPreferences.cs'),
];
const assetStubCs = path.join(workDir, 'AssetLoaderStub.cs');
fs.writeFileSync(assetStubCs, `
namespace PetTower.Core {
    public static class AssetLoader {
        public static UnityEngine.AudioClip LoadAudioSync(string p) => null;
        public static void LoadAudioAsync(string p, System.Action<UnityEngine.AudioClip> cb) => cb?.Invoke(null);
        public static string GetCdnUrl(string p) => p ?? "";
    }
}
`, 'utf8');

const testExe = path.join(runDir, 'PetTowerTests.dll');
compileAssembly(
  'PetTower.HeadlessTests',
  testExe,
  [stubCs, assetStubCs, nunitShimCs, runnerCs, ...headlessRuntimeCs, ...allTestCs],
  [...netRefs, newtonsoftDll],
  ['NET_STANDARD_2_1'],
  'exe',
);

fs.writeFileSync(path.join(runDir, 'PetTowerTests.runtimeconfig.json'), JSON.stringify({
  runtimeOptions: {
    tfm: 'net8.0',
    framework: { name: 'Microsoft.NETCore.App', version: '8.0.0' },
  },
}, null, 2));

const nunitXmlPath = path.join(root, 'tmp', 'nunit-results.xml');
console.log('[NUnit] Running EditMode compatibility & golden formula tests...');
execFileSync(dotnet, [testExe, nunitXmlPath], { stdio: 'inherit', cwd: root });

// 4. Static Missing Script check
const sceneText = fs.readFileSync(path.join(root, 'unity/Assets/Scenes/Main.unity'), 'utf8');
if (sceneText.includes('m_Script: {fileID: 0}')) {
  console.error('[verify] Missing Script detected in Main.unity!');
  process.exit(1);
}
console.log('[verify] Scene integrity OK: 0 Missing Scripts in Main.unity');
// 5. WebGL .jslib Emscripten link-integrity check (blocks $Helper tree-shake crashes before 5-min export)
const dyVerify = path.join(root, 'scripts/verify-douyin-export.mjs');
if (fs.existsSync(dyVerify)) {
  execFileSync(process.execPath, [dyVerify, '--jslib-only'], { stdio: 'inherit', cwd: root });
}
fs.rmSync(workDir, { recursive: true, force: true });
