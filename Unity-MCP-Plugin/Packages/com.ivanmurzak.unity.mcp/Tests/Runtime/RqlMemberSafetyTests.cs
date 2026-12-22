/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2026 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using com.IvanMurzak.Unity.MCP.Runtime.Rql;
using com.IvanMurzak.McpPlugin.Rql;
using NUnit.Framework;
using Rql;
using Rql.Execution;
using UnityEngine;
using Component = UnityEngine.Component;
using Object = UnityEngine.Object;

namespace com.IvanMurzak.Unity.MCP.Runtime.Tests
{
    /// <summary>
    /// Reading an engine value through RQL changes nothing and logs no error; the always-on part of the crash sweep
    /// (tests/rql-sweep). RqlMemberSafetyEditorTests: the same cases with the Editor engine.
    /// </summary>
    public class RqlMemberSafetyTests
    {
        public struct Swizzled
        {
            public int x;
            [EditorBrowsable(EditorBrowsableState.Never)] public Swizzled xx => this;
            [EditorBrowsable(EditorBrowsableState.Never)] public int raw; // a field is the value
        }

        public class Reflected
        {
            public Type type = typeof(Light);
            public Type[] types = { typeof(Light), typeof(Camera) };
            public MethodInfo? method;
            public PropertyInfo? property;
            public FieldInfo[]? fields;
            public Assembly? assembly;
            public Module? module;
            public ParameterInfo? parameter;
            public int kept = 7;
        }

        readonly List<Object> _created = new List<Object>();
        readonly List<string> _errors = new List<string>();

        protected virtual RqlEngine Engine => RqlRuntime.Engine;
        protected virtual RqlToolBinding Binding => RqlRuntime.Binding;

        [SetUp]
        public void SetUp()
        {
            Application.logMessageReceived += Log;
            Engine.AddSource("safety", () => _value, "the value under test", typeof(object));
        }

        [TearDown]
        public void TearDown()
        {
            Application.logMessageReceived -= Log;
            foreach (var o in _created)
                if (o != null) Object.DestroyImmediate(o);
            _created.Clear();
            _value = null;
        }

        [OneTimeTearDown]
        public virtual void ForgetTheSource() => RqlRuntime.Reset();

        static object? _value;

        void Log(string text, string stack, LogType kind)
        {
            if (kind != LogType.Log && kind != LogType.Warning) _errors.Add(text);
        }

        T New<T>(T o) where T : Object
        {
            _created.Add(o);
            return o;
        }

        Component Add(Type type)
        {
            var go = New(new GameObject("safety"));
            var c = go.GetComponent(type);
            return c != null ? c : go.AddComponent(type);
        }

        Material MaterialOf(string shader) => New(new Material(Shader.Find(shader)));

        static HashSet<int> Loaded() => new HashSet<int>(Resources.FindObjectsOfTypeAll(typeof(Object)).Select(o => o.GetHashCode()));

        string Show(object value)
        {
            Assert.IsTrue(Binding.TryPresent(value, out var text), value.GetType().Name + ": " + text);
            return text;
        }

        QueryResult Mutate(string query) => Engine.Execute(query, null, new QueryOptions { AllowMutation = true });

        /// <summary>A number that changes when Unity marks the object (or its scene) as changed.</summary>
        protected virtual int Changes(object value) => 0;

        /// <summary>Every way a value is shown without naming a member.</summary>
        void ReadUnasked(object value)
        {
            _value = value;
            foreach (var shown in new[] { value, new[] { value }, new List<object> { value }, new Dictionary<string, object> { ["k"] = value } }) Show(shown);
            foreach (var query in new[] { "safety", "safety | describe", "safety | recurse max-depth=2 | first 500 | count" })
                Assert.IsTrue(Engine.Execute(query).Ok, value.GetType().Name + ": " + query);
        }

        // The modules' own types; a package's are in the sweep only (the plugin does not reference it).
        IEnumerable<(string name, Func<object> make)> Values()
        {
            foreach (var type in new[]
                     {
                         typeof(Transform), typeof(RectTransform), typeof(MeshFilter), typeof(MeshRenderer), typeof(SkinnedMeshRenderer), typeof(LineRenderer),
                         typeof(TrailRenderer), typeof(SpriteRenderer), typeof(Camera), typeof(Light), typeof(ReflectionProbe), typeof(LODGroup),
                         typeof(Skybox), typeof(FlareLayer), typeof(LightProbeGroup), typeof(OcclusionArea),
                     })
                yield return (type.Name, () => Add(type));
            foreach (var (name, type) in new[] { "BoxCollider", "MeshCollider", "Rigidbody", "CharacterController", "HingeJoint" }
                         .Select(n => (n, Type.GetType("UnityEngine." + n + ", UnityEngine.PhysicsModule"))).Where(t => t.Item2 != null))
                yield return (name, () => Add(type!));
            yield return ("GameObject", () => New(new GameObject("safety")));
            yield return ("Mesh", () => New(new Mesh()));
            yield return ("Texture2D", () => New(new Texture2D(2, 2)));
            yield return ("RenderTexture", () => New(new RenderTexture(2, 2, 0)));
            yield return ("TextAsset", () => New(new TextAsset("text")));
            yield return ("Material without a color", () => MaterialOf("Hidden/InternalErrorShader"));
            yield return ("zero Matrix4x4", () => default(Matrix4x4));
            yield return ("AnimationCurve", () => AnimationCurve.Linear(0, 0, 1, 1));
            yield return ("Gradient", () => new Gradient());
            yield return ("Scene", () => default(UnityEngine.SceneManagement.Scene));
            yield return ("RaycastHit", () => default(RaycastHit));
            yield return ("AnimationEvent", () => new AnimationEvent());
            // Native getters that crash 2022.3: last, so a crash names it (the sweep journals every read).
            foreach (var name in new[]
                     {
                         "UnityEngine.Rendering.LocalKeyword, UnityEngine.CoreModule", "UnityEngine.Rendering.LocalKeywordSpace, UnityEngine.CoreModule",
                         "UnityEngine.Audio.ControlContext, UnityEngine.AudioModule", "UnityEngine.Audio.ControlContext+Manual, UnityEngine.AudioModule", "UnityEngine.ModifiableContactPair, UnityEngine.PhysicsModule",
                         "UnityEngine.Subsystems.ExampleSubsystemDescriptor, UnityEngine.SubsystemsModule", "UnityEngine.Subsystems.ExampleSubsystem, UnityEngine.SubsystemsModule",
                         "UnityEngine.VFX.VFXSpawnerState, UnityEngine.VFXModule", "UnityEngine.Jobs.TransformAccess, UnityEngine.CoreModule",
                     })
                // A class whose constructor IL2CPP stripped (nothing calls it) is one no code of the player makes.
                if (Type.GetType(name) is { } handle && (handle.IsValueType || handle.GetConstructor(Type.EmptyTypes) != null))
                    yield return (name, () => Activator.CreateInstance(handle)!);
        }

        [Test]
        public void ReadingLeavesNothingBehindAndLogsNoError()
        {
            var problems = new List<string>();
            foreach (var (name, make) in Values())
            {
                var first = make();
                var value = make();
                _errors.Clear();
                ReadUnasked(first); // what an engine loads once (a default font, a built-in mesh)
                var before = Loaded();
                var changes = Changes(value);
                ReadUnasked(value); // another one: a getter that makes a copy makes it at its first read
                var added = Resources.FindObjectsOfTypeAll(typeof(Object)).Where(o => !before.Contains(o.GetHashCode())).Select(o => o.GetType().Name + " " + o.name).ToList();
                if (added.Count > 0) problems.Add(name + " added " + string.Join(", ", added));
                if (Changes(value) != changes) problems.Add(name + " was marked changed");
                if (_errors.Count > 0) problems.Add(name + " logged " + string.Join(" / ", _errors));
            }
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        static Type Found(string name)
        {
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).FirstOrDefault(t => t != null);
            if (type == null) Assert.Ignore("no " + name + " here");
            return type!;
        }

        // Types of modules and packages this project may lack; members a player may have stripped.
        [TestCase("UnityEngine.MeshFilter", "mesh")]
        [TestCase("UnityEngine.BoxCollider", "material")]
        [TestCase("UnityEngine.WheelCollider", "material")]
        [TestCase("UnityEngine.SkinnedMeshRenderer", "bounds localBounds")]
        [TestCase("UnityEngine.ParticleSystem", "collision")]
        [TestCase("UnityEngine.RenderTexture", "colorBuffer depthBuffer")]
        [TestCase("UnityEngine.TerrainData", "heightmapTexture holesTexture")]
        [TestCase("UnityEngine.AnimationEvent", "animationState animatorStateInfo animatorClipInfo")]
        [TestCase("UnityEngine.AI.NavMeshAgent", "remainingDistance isStopped")]
        [TestCase("UnityEngine.EventSystems.StandaloneInputModule", "input")]
        [TestCase("UnityEngine.UI.Image", "materialForRendering")]
        [TestCase("UnityEngine.Rendering.Volume", "profile")]
        [TestCase("TMPro.TextMeshPro", "mesh meshFilter canvasRenderer depth fontMaterial fontMaterials textInfo")]
        [TestCase("TMPro.TextMeshProUGUI", "fontMaterial fontMaterials textInfo")]
        [TestCase("TMPro.TMP_SubMeshUI", "mesh material")]
        [TestCase("UnityEngine.SocialPlatforms.Impl.Leaderboard", "loading")]
        [TestCase("UnityEngine.TextCore.Glyph", "metrics glyphRect")]
        public void ReadOnlyWhenNamed(string typeName, string members)
        {
            var type = Found(typeName);
            var seen = 0;
            foreach (var member in members.Split(' '))
            {
                var known = Engine.Types.Info(type).Find(member);
                if (known != null) seen++;
                if (Application.isEditor) Assert.IsNotEmpty(type.GetMember(member), "a member of that name"); // a player may have stripped it
                if (known != null) Assert.IsTrue(known.ExplicitOnly || known.Member == null, member); // or an adapter of its own (an extension) replaces it
            }
            if (Application.isEditor) Assert.Greater(seen, 0, "a member RQL knows");
        }

        [TestCase("UnityEngine.LowLevelPhysics.GeometryHolder")]
        [TestCase("UnityEngine.TransformHandle")]
        public void HandlesThatAreInvalidOutsideTheirOwnerAreNoMembers(string typeName)
        {
            var type = Found(typeName);
            Assert.IsEmpty(Engine.Types.Info(typeof(Transform)).Members.Where(m => m.Type == type));
            var holder = Activator.CreateInstance(typeof(List<>).MakeGenericType(type))!;
            Assert.IsEmpty(Engine.Types.Info(typeof(KeyValuePair<,>).MakeGenericType(typeof(int), holder.GetType())).Members.Where(m => m.Name == "Value"), "in a list");
        }

        [TestCase("UnityEngine.Transform")]
        [TestCase("UnityEngine.RectTransform")]
        [TestCase("UnityEngine.Animation")]
        public void AComponentThatEnumeratesIsAnObject(string typeName)
        {
            var type = Found(typeName);
            Assert.IsTrue(Engine.Types.Info(type).IsObject);
            Assert.IsNotNull(Engine.Types.Info(type).Find("gameObject"));
        }

        [Test]
        public void ARendererMaterialIsTheSharedOne()
        {
            var renderer = (MeshRenderer)Add(typeof(MeshRenderer));
            var material = MaterialOf("Hidden/InternalErrorShader");
            renderer.sharedMaterial = material;
            _value = renderer;
            foreach (var member in new[] { "material", "materials" })
                Assert.IsTrue(Engine.Execute("safety | select " + member).Ok);
            Assert.AreSame(material, renderer.sharedMaterial, "material is the shared one");
        }

#if !UNITY_6000_6_OR_NEWER
        [Test]
        public void AnArticulationBodyWithoutANativeBodyRefusesTheSettersThatCrash()
        {
            var type = Type.GetType("UnityEngine.ArticulationBody, UnityEngine.PhysicsModule");
            if (type == null || Engine.Types.Info(type).Find("automaticCenterOfMass") == null) Assert.Ignore("no ArticulationBody here");
            var body = Add(type!);
            _value = body;
            foreach (var member in new[] { "automaticCenterOfMass", "automaticInertiaTensor" })
            {
                QueryResult Set() => Mutate("safety | set " + member + " = false");
                body.gameObject.SetActive(true);
                Assert.IsTrue(Set().Ok, member);
                body.gameObject.SetActive(false);
                StringAssert.Contains("active and enabled", string.Join("; ", Set().Diagnostics.Select(d => d.Message)), member);
            }
        }
#endif

        [Test]
        public void AWheelColliderIsReadWithAndWithoutItsRigidbody()
        {
            var type = Type.GetType("UnityEngine.WheelCollider, UnityEngine.VehiclesModule");
            var bodyType = Type.GetType("UnityEngine.Rigidbody, UnityEngine.PhysicsModule");
            if (type == null || bodyType == null || Engine.Types.Info(type).Find("suspensionExpansionLimited") == null) Assert.Ignore("no WheelCollider here");
            object? Limited()
            {
                var values = Engine.EvaluateLive("safety | get suspensionExpansionLimited", out var problems);
                Assert.IsEmpty(problems);
                return values.SingleOrDefault();
            }
            var wheel = Add(type!);
            _value = wheel;
            ReadUnasked(wheel);
            Assert.IsNull(Limited(), "no Rigidbody");
            Assert.IsFalse(Mutate("safety | set suspensionExpansionLimited = true").Ok);
            wheel.gameObject.AddComponent(bodyType!);
            Assert.AreEqual(false, Limited(), "with a Rigidbody");
            wheel.gameObject.SetActive(false);
            Assert.IsNull(Limited(), "inactive");
        }

        // A struct with an optional pointer is no handle: read and written as any other value.
        [Test]
        public void AValueWithAnOptionalPointerIsRead()
        {
            foreach (var (name, values) in new[]
                     {
                         ("UnityEngine.ParticleSystem+Burst, UnityEngine.ParticleSystemModule", "time=0.5 cycleCount=3 repeatInterval=0.25"),
                         ("UnityEngine.Rendering.AttachmentDescriptor, UnityEngine.CoreModule", "clearDepth=0.5 clearStencil=7"),
                         ("UnityEngine.Rendering.RenderTargetBinding, UnityEngine.CoreModule", "flags=ReadOnlyDepth"),
                     })
            {
                if (Type.GetType(name) is not { } type) continue;
                var holder = Activator.CreateInstance(typeof(Boxed<>).MakeGenericType(type))!;
                _value = holder;
                foreach (var pair in values.Split(' ').Select(v => v.Split('=')))
                {
                    var target = "value." + pair[0];
                    if (Engine.Types.Info(type).Find(pair[0]) is not { CanWrite: true } member)
                    {
                        if (Application.isEditor) Assert.Fail(target + " is no member that can be written");
                        continue; // stripped
                    }
                    Assert.IsNull(Nullable.GetUnderlyingType(member.Type), target);
                    var set = Mutate($"safety | set {target} = " + (member.Type.IsEnum ? "\"" + pair[1] + "\"" : pair[1]));
                    Assert.IsTrue(set.Ok, target + ": " + string.Join("; ", set.Diagnostics.Select(d => d.Message)));
                    Assert.AreEqual(pair[1], Convert.ToString(Engine.EvaluateLive("safety | get " + target, out _).Single(), System.Globalization.CultureInfo.InvariantCulture), target);
                }
            }
        }

        [Test]
        public void AGuardedMemberKeepsItsRules()
        {
            var handle = Type.GetType("UnityEngine.Jobs.TransformAccess, UnityEngine.CoreModule")!;
            var table = Engine.Types.Info(handle);
            Assert.IsTrue(table.WritesThrough);
            Assert.AreEqual(typeof(Vector3), table.Find("position")!.Type);
            var guarded = new RqlEngine();
            guarded.AddAdapter(new com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters.NativeHandle_Adapter(handle)); // configured after Ruled
            guarded.AddAdapter(new Ruled(handle));
            var position = guarded.Types.Info(handle).Find("position")!;
            Assert.IsTrue(position.ExplicitOnly);
            Assert.IsTrue(position.Owning);
            Assert.IsFalse(position.CanWrite);
        }

        // Never called: IL2CPP keeps the engine members that code names.
        static void KeepMembers(UnityEngine.Jobs.TransformAccess handle) => handle.position = handle.position;

        sealed class Ruled : RqlTypeAdapter
        {
            public Ruled(Type type) : base(type) { }
            public override void ConfigureMembers(MemberTable members) => members.ExplicitOnly("position").ReadOnly("position");
        }

        public class Boxed<T>
        {
            public T value = default!;
        }

        [Test]
        public void AnEmptyTagIsRefusedOnAComponentToo()
        {
            foreach (var o in new Object[] { New(new GameObject("safety")), Add(typeof(Light)) })
            {
                _value = o;
                _errors.Clear();
                Assert.IsFalse(Mutate("safety | set tag = \"\"").Ok, o.GetType().Name);
                Assert.IsEmpty(_errors, o.GetType().Name);
            }
        }

        [Test]
        public void AMaterialShowsTheSafeMembersAndItsShaderProperties()
        {
            var plain = MaterialOf("Hidden/InternalErrorShader");
            var info = Engine.Types.Info(typeof(Material));
            foreach (var member in new[] { "mainTextureOffset", "mainTextureScale", "shaderKeywords" }) Assert.IsNull(info.Find(member), member);
            _errors.Clear();
            _value = plain;
            Assert.AreEqual(1, Engine.EvaluateLive("safety | where color is null and mainTexture is null", out _).Count);
            Assert.IsEmpty(_errors);
            var sprite = Shader.Find("Sprites/Default");
            if (sprite == null) Assert.Ignore("the player has no Sprites/Default");
            var colored = New(new Material(sprite));
            // A headless player (CI) can give the shader without its properties; RQL then has nothing to set.
            if (!colored.HasProperty("_Color")) Assert.Ignore("Sprites/Default has no _Color in this player");
            _value = colored;
            var set = Mutate("safety | set color = \"#ff0000\", properties[\"_Color\"].a = 0.5");
            Assert.IsTrue(set.Ok, string.Join("; ", set.Diagnostics.Select(d => d.Message)));
            Assert.AreEqual(new Color(1, 0, 0, 0.5f), colored.GetColor("_Color"));
        }

        [Test]
        public void ATypeIsShownByItsNameAndTheReflectionGraphIsNot()
        {
            var value = new Reflected { method = typeof(Light).GetMethod("Reset"), assembly = typeof(Light).Assembly, module = typeof(Light).Module };
            var text = Show(value);
            StringAssert.Contains("UnityEngine.Light", text);
            StringAssert.Contains("UnityEngine.Camera", text);
            StringAssert.DoesNotContain("CustomAttributes", text);
            StringAssert.DoesNotContain("DeclaredConstructors", text);
            Assert.Less(text.Length, 600, text);
            StringAssert.DoesNotContain("getter-threw", text);
        }

        [Test]
        public void SwizzlesAndDerivedMembersAreReadOnlyWhenNamed()
        {
            Assert.IsTrue(Engine.Types.Info(typeof(Swizzled)).Find("xx")!.ExplicitOnly);
            StringAssert.DoesNotContain("xx", Show(new Swizzled { x = 5 }));
            _value = new Swizzled { x = 5 };
            Assert.AreEqual(5, Engine.EvaluateLive("safety | get xx.x", out _).Single(), "still reachable");
            StringAssert.Contains("raw:7", Show(new Swizzled { raw = 7 }).Replace(" ", ""));

            var matrix = Show(Matrix4x4.identity);
            StringAssert.Contains("m00", matrix);
            StringAssert.DoesNotContain("lossyScale", matrix);
            _value = Matrix4x4.Scale(Vector3.one * 2);
            Assert.AreEqual(Vector3.one * 2, Engine.EvaluateLive("safety | get lossyScale", out _).Single());

            var text = New(new TextAsset("hello"));
            Assert.IsTrue(Engine.Types.Info(typeof(TextAsset)).Find("bytes")?.ExplicitOnly ?? true);
            StringAssert.DoesNotContain("bytes", Show(text));
        }

        [Test]
        public void ObsoleteEngineMembersAreHiddenOutsideUnityObjectsToo()
        {
            foreach (var type in new[] { typeof(RaycastHit), typeof(Bounds), typeof(Ray), typeof(AnimationCurve), typeof(Gradient), typeof(Camera), typeof(Keyframe) })
                foreach (var m in Engine.Types.Info(type).Members)
                    Assert.IsFalse(m.Member?.IsDefined(typeof(ObsoleteAttribute), true) ?? false, type.Name + "." + m.Name);
            Assert.IsNull(Engine.Types.Info(typeof(Keyframe)).Find("tangentMode"));
        }
    }
}
