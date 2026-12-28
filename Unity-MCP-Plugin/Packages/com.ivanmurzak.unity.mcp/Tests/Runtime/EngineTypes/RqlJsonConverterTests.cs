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
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.McpPlugin.Common.Model;
using com.IvanMurzak.ReflectorNet;
using com.IvanMurzak.Unity.MCP.Runtime.Rql;
using com.IvanMurzak.McpPlugin.Rql;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace com.IvanMurzak.Unity.MCP.Runtime.Tests
{
    public static class RqlJsonTestMethods
    {
        public class Holder
        {
            public Vector3 at;
            public List<Color>? colors;
            public GameObject? target;
            public Vector3? maybe;
        }

        public static object? Returned;

        public static string Take(Vector3 value) => "got " + value.ToString("F1");
        public static string TakeMaybe(Vector3? value) => "got " + value;
        public static string TakeMany(Vector3[] value) => "got " + string.Join(" ", value.Select(v => v.ToString("F1")));
        public static string TakeColor(Color value) => "got " + value.r + value.g + value.b + value.a;
        public static string TakeRect(Rect value) => "got " + value.width;
        public static string TakeTarget(GameObject? value) => "got " + NameOf(value);
        public static string TakeHolder(Holder value) => "got " + value.at.ToString("F1") + " " + value.colors?.Count + " " + NameOf(value.target);
        public static object? Give() => Returned;

        // The call runs on a background thread.
        static string NameOf(GameObject? value) => com.IvanMurzak.ReflectorNet.Utils.MainThread.Instance.Run(() => value != null ? value.name : "null");
    }

    /// <summary>
    /// Values of Unity types where no tool binding converts: the default Reflector's converter, through RQL
    /// (RqlJsonConverterEditorTests: with the Editor plugin's Reflector).
    /// </summary>
    public class RqlJsonConverterTests
    {
        class Probe : UnityMcpPluginRuntime { }

        readonly List<Object> _created = new List<Object>();
        Reflector _reflector = null!;

        protected virtual Reflector CreateReflector()
        {
            RqlRuntime.Reset();
            return new Probe().CreateDefaultReflector();
        }

        [SetUp]
        public void SetUp()
        {
            LogAssert.ignoreFailingMessages = true; // McpPlugin logs a refused call
            _reflector = CreateReflector();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in _created)
                if (o != null) Object.DestroyImmediate(o);
            _created.Clear();
        }

        T New<T>(T o, string name) where T : Object
        {
            _created.Add(o);
            o.name = name;
            return o;
        }

        // WriteIndented is on in the Reflector's options: compare without it.
        string Write(object? value) => JsonSerializer.SerializeToNode(value, _reflector.JsonSerializerOptions)?.ToJsonString() ?? "null";

        object? Read(string json, Type type) => JsonSerializer.Deserialize(json, type, _reflector.JsonSerializerOptions);

        static string RefText(Object o) => o.GetType().Name + "#" + RqlRuntime.IdOf(o);

        static string RefJson(Object o) => "{\"$ref\":\"" + RefText(o) + "\",\"name\":\"" + o.name + "\"}";

        static string Find(string name) => JsonSerializer.Serialize("unity.find(\"" + name + "\")");

        // The shapes of plugin 1.15.0.
        static IEnumerable<(object value, string json)> Values()
        {
            yield return (new Vector2(1, 2.5f), "{\"x\":1,\"y\":2.5}");
            yield return (new Vector3(1, 2.5f, -3), "{\"x\":1,\"y\":2.5,\"z\":-3}");
            yield return (new Vector4(1, 2, 3, 4), "{\"x\":1,\"y\":2,\"z\":3,\"w\":4}");
            yield return (new Vector2Int(1, -2), "{\"x\":1,\"y\":-2}");
            yield return (new Vector3Int(1, -2, 3), "{\"x\":1,\"y\":-2,\"z\":3}");
            yield return (new Quaternion(0, 0.5f, 0, 0.25f), "{\"x\":0,\"y\":0.5,\"z\":0,\"w\":0.25}");
            yield return (new Color(1, 0.5f, 0, 0.25f), "{\"r\":1,\"g\":0.5,\"b\":0,\"a\":0.25}");
            yield return (new Color32(255, 128, 1, 64), "{\"r\":255,\"g\":128,\"b\":1,\"a\":64}");
            yield return (new Rect(1, 2, 33, 44), "{\"x\":1,\"y\":2,\"width\":33,\"height\":44}");
            yield return (new RectInt(1, 2, 33, 44), "{\"x\":1,\"y\":2,\"width\":33,\"height\":44}");
            yield return (new Bounds(new Vector3(1, 2, 3), new Vector3(4, 6, 8)), "{\"center\":{\"x\":1,\"y\":2,\"z\":3},\"size\":{\"x\":4,\"y\":6,\"z\":8}}");
            yield return (new BoundsInt(new Vector3Int(1, 2, 3), new Vector3Int(4, 6, 8)), "{\"position\":{\"x\":1,\"y\":2,\"z\":3},\"size\":{\"x\":4,\"y\":6,\"z\":8}}");
            yield return (new Ray(Vector3.one, Vector3.up), "{\"origin\":{\"x\":1,\"y\":1,\"z\":1},\"direction\":{\"x\":0,\"y\":1,\"z\":0}}");
            yield return (new Plane(Vector3.up, 2), "{\"normal\":{\"x\":0,\"y\":1,\"z\":0},\"distance\":2}");
            yield return ((LayerMask)5, "{\"value\":5}");
#if UNITY_6000_5_OR_NEWER
            yield return (EntityId.FromULong(123456789012345), "\"123456789012345\"");
#endif
        }

        [Test]
        public void ValuesAreWrittenAsObjectsAndReadBack()
        {
            foreach (var (value, json) in Values())
            {
                Assert.AreEqual(json, Write(value), value.GetType().Name);
                Assert.AreEqual(value, Read(json, value.GetType()), json);
            }
            Assert.AreEqual("[{\"x\":1,\"y\":2,\"z\":3},null]", Write(new Vector3?[] { new Vector3(1, 2, 3), null }));
            var odd = new Vector3(float.NaN, float.NegativeInfinity, float.PositiveInfinity);
            Assert.AreEqual("{\"x\":\"NaN\",\"y\":\"-Infinity\",\"z\":\"Infinity\"}", Write(odd));
            foreach (var form in new[] { Write(odd), "\"(NaN, -Infinity, Infinity)\"", "[\"NaN\", \"-Infinity\", \"Infinity\"]" })
                Assert.AreEqual(odd.ToString(), Read(form, typeof(Vector3))!.ToString(), form);
            // Every bit of a float, in the fewest digits.
            foreach (var (x, text) in new[]
                     {
                         (1.23456f, "1.23456"), (0.1f, "0.1"), (1f / 3f, "0.33333334"), (16777216f, "16777216"), (123456.79f, "123456.79"), (-0.5f, "-0.5"),
                         (float.MaxValue, "3.4028235E+38"), (float.Epsilon, "1E-45"), (1e-7f, "1E-07"), (Mathf.PI / 2, "1.5707964"),
                         (-0f, "-0"),
                     })
            {
                Assert.AreEqual("{\"x\":" + text + ",\"y\":0,\"z\":0}", Write(new Vector3(x, 0, 0)));
                var back = (Vector3)Read(Write(new Vector3(x, 0, 0)), typeof(Vector3))!;
                Assert.AreEqual(BitConverter.DoubleToInt64Bits(x), BitConverter.DoubleToInt64Bits(back.x), text);
            }
            StringAssert.StartsWith("{\"center\":{\"x\":1.23456,", Write(new Bounds(Vector3.one * 1.23456f, Vector3.one)), "a struct in a struct");
            var matrix = Matrix4x4.TRS(Vector3.one, Quaternion.Euler(10, 20, 30), Vector3.one * 2);
            Assert.AreEqual(matrix, Read(Write(matrix), typeof(Matrix4x4)));
        }

        [Test]
        public void GradientAndCurve()
        {
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.red, 0), new GradientColorKey(Color.blue, 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
            var json = Write(gradient);
            StringAssert.StartsWith("{\"colorKeys\":[{\"color\":{\"r\":1,\"g\":0,\"b\":0,\"a\":1},\"time\":0}", json);
            StringAssert.EndsWith("\"mode\":\"Blend\"}", json);
            Assert.AreEqual(gradient, Read(json, typeof(Gradient)), json);
            Assert.IsNotNull(Read("[[\"#ff0000\", 0], [\"#0000ff\", 1]]", typeof(Gradient)));
            var curve = AnimationCurve.Linear(0, 0, 1, 2);
            json = Write(curve);
            StringAssert.Contains("\"keys\":[{\"time\":0,", json);
            StringAssert.DoesNotContain("tangentMode", json);
            Assert.AreEqual(curve, Read(json, typeof(AnimationCurve)), json);
            var stepped = new AnimationCurve(new Keyframe(0, 0, 0, float.PositiveInfinity), new Keyframe(1, 1, float.NegativeInfinity, 0));
            Assert.AreEqual(stepped, Read(Write(stepped), typeof(AnimationCurve)));
            Assert.AreEqual(new AnimationCurve(new Keyframe(0, 0), new Keyframe(1, 1)), Read("[[0, 0], [1, 1]]", typeof(AnimationCurve)));
        }

        [Test]
        public void EveryFormIsRead()
        {
            foreach (var form in new[] { "[1,2,3]", "{\"x\":1,\"y\":2,\"z\":3}", "\"(1, 2, 3)\"", "\"[1, 2, 3]\"", "\"{x: 1, y: 2, z: 3}\"" })
            {
                Assert.AreEqual(new Vector3(1, 2, 3), Read(form, typeof(Vector3)), form);
                Assert.AreEqual(new Vector3(1, 2, 3), Read(form, typeof(Vector3?)), form);
            }
            Assert.AreEqual(Color.red, Read("\"#ff0000\"", typeof(Color)));
            Assert.IsNull(Read("null", typeof(Vector3?)));
            Assert.IsNull(Read("null", typeof(GameObject)));
            foreach (var wrong in new[] { "null", "\"nonsense\"", "[1,2,3,4,5]", "{\"q\":1}" })
            {
                var e = Assert.Throws<JsonException>(() => Read(wrong, typeof(Vector3)), wrong);
                StringAssert.Contains("Vector3", e.Message, wrong);
            }
        }

        [Test]
        public void AUnityObjectIsWrittenAsItsReference()
        {
            var go = New(new GameObject(), "JsonTarget");
            var all = new Object[]
            {
                go, go.transform, go.AddComponent<Light>(), New(new Mesh(), "JsonMesh"), New(new Texture2D(2, 2), "JsonTexture"),
                New(ScriptableObject.CreateInstance<ObjectRefTestScriptable>(), "JsonScriptable"),
            };
            foreach (var o in all)
            {
                Assert.AreEqual(RefJson(o), Write(o));
                Assert.AreSame(o, Read(RefJson(o), o.GetType()));
                Assert.AreSame(o, Read(JsonSerializer.Serialize("ref(\"" + RefText(o) + "\")"), o.GetType()));
            }
            Assert.AreSame(go, Read(Find("JsonTarget"), typeof(GameObject)));
            Assert.Throws<JsonException>(() => Read(JsonSerializer.Serialize("ref(\"GameObject#" + RqlRuntime.IdOf(go.transform) + "\")"), typeof(GameObject)));
            var gone = New(new GameObject(), "JsonGone");
            Object.DestroyImmediate(gone);
            Assert.AreEqual("null", Write(gone));
            var holder = new RqlJsonTestMethods.Holder { at = Vector3.one, colors = new List<Color> { Color.red }, target = go };
            Assert.AreEqual("{\"at\":{\"x\":1,\"y\":1,\"z\":1},\"colors\":[{\"r\":1,\"g\":0,\"b\":0,\"a\":1}],\"target\":" + RefJson(go) + "}", Write(holder));
            var scene = Write(go.scene);
            StringAssert.Contains("\"isLoaded\":true", scene);
            Assert.Less(scene.Length, 2000);
        }

        /// <summary>A list of numbers converts without the main thread (blocked here): a hop per element would cost frames.</summary>
        [Test]
        public void NumbersConvertOnTheCallingThread()
        {
            Write(Vector3.one); // the engine is created on the main thread
            var points = Enumerable.Range(0, 1000).Select(i => new Vector3(i, i, i)).ToArray();
            var work = Task.Run(() =>
            {
                Write(AnimationCurve.Linear(0, 0, 1, 1));
                Write(new Gradient());
                return (Vector3[])Read(Write(points), typeof(Vector3[]))!;
            });
            Assert.IsTrue(work.Wait(10000));
            Assert.AreEqual(points, work.Result);
        }

        static IEnumerator Wait(Task task) => RqlRuntimeToolTests.Wait(task);

        [UnityTest]
        public IEnumerator PromptsAndToolsWithoutABindingTakeEveryForm()
        {
            New(new GameObject(), "JsonTarget");
            foreach (var (method, json, expected) in new[]
            {
                (nameof(RqlJsonTestMethods.Take), "[1,2,3]", "got (1.0, 2.0, 3.0)"),
                (nameof(RqlJsonTestMethods.Take), "\"(1, 2, 3)\"", "got (1.0, 2.0, 3.0)"),
                (nameof(RqlJsonTestMethods.Take), "\"[1, 2, 3]\"", "got (1.0, 2.0, 3.0)"),
                (nameof(RqlJsonTestMethods.Take), "{\"x\":1,\"y\":2,\"z\":3}", "got (1.0, 2.0, 3.0)"),
                (nameof(RqlJsonTestMethods.TakeMaybe), "null", "got "),
                (nameof(RqlJsonTestMethods.TakeMany), "[[1,2,3],\"(4, 5, 6)\"]", "got (1.0, 2.0, 3.0) (4.0, 5.0, 6.0)"),
                (nameof(RqlJsonTestMethods.TakeColor), "\"#ff0000\"", "got 1001"),
                (nameof(RqlJsonTestMethods.TakeRect), "{\"x\":1,\"y\":2,\"width\":33,\"height\":44}", "got 33"),
                (nameof(RqlJsonTestMethods.TakeTarget), Find("JsonTarget"), "got JsonTarget"),
                (nameof(RqlJsonTestMethods.TakeHolder), "{\"at\":[1,2,3],\"colors\":[\"#ffffff\"],\"target\":" + Find("JsonTarget") + "}", "got (1.0, 2.0, 3.0) 1 JsonTarget"),
            })
            {
                var arguments = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>("{\"value\":" + json + "}")!;
                var info = typeof(RqlJsonTestMethods).GetMethod(method)!;
                // As calls arrive: on a background thread.
                var prompt = RunPrompt.CreateFromStaticMethod(_reflector, method, null, info);
                var asked = Task.Run(() => prompt.Run("1", arguments));
                yield return Wait(asked);
                var text = string.Concat(asked.Result.Messages.Select(m => m.Content.Text));
                Assert.AreEqual(ResponseStatus.Success, asked.Result.Status, json + " " + text);
                Assert.AreEqual(expected, text, json);

                var tool = RunTool.CreateFromStaticMethod(_reflector, null, method, info);
                var called = Task.Run(() => tool.Run("1", arguments));
                yield return Wait(called);
                Assert.AreEqual(ResponseStatus.Success, called.Result.Status, json);
                Assert.AreEqual(expected, called.Result.StructuredContent!["result"]!.GetValue<string>(), json);
            }
        }

        [Test]
        public void AUnityTypeIsNoKey()
        {
            Assert.Throws<NotSupportedException>(() => Write(new Dictionary<Vector3Int, int> { [Vector3Int.one] = 1 }));
            Assert.Throws<NotSupportedException>(() => Read("{\"(1, 1, 1)\": 1}", typeof(Dictionary<Vector3Int, int>)));
        }

        [System.Text.Json.Serialization.JsonConverter(typeof(OwnConverter))]
        class Own : ScriptableObject { }

        class OwnConverter : System.Text.Json.Serialization.JsonConverter<Own>
        {
            public override Own Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => throw new NotSupportedException();
            public override void Write(Utf8JsonWriter writer, Own value, JsonSerializerOptions options) => writer.WriteStringValue("own");
        }

        [Test]
        public void ATypeWithItsOwnConverterKeepsIt() => Assert.AreEqual("\"own\"", Write(New(ScriptableObject.CreateInstance<Own>(), "JsonOwn")));

        /// <summary>The first reading of a curve and a gradient on a background thread (their enums' names).</summary>
        [UnityTest]
        public IEnumerator CurvesAreReadOnABackgroundThread()
        {
            ResetEngine();
            _reflector = CreateReflector();
            var curve = "{\"keys\":[{\"time\":0,\"value\":1,\"weightedMode\":\"Both\"}],\"preWrapMode\":\"PingPong\"}";
            var work = Task.Run(() => ((AnimationCurve)Read(curve, typeof(AnimationCurve))!, (Gradient)Read("{\"mode\":\"Fixed\"}", typeof(Gradient))!));
            yield return Wait(work);
            Assert.AreEqual(WrapMode.PingPong, work.Result.Item1.preWrapMode);
            Assert.AreEqual(WeightedMode.Both, work.Result.Item1.keys[0].weightedMode);
            Assert.AreEqual(GradientMode.Fixed, work.Result.Item2.mode);
        }

        protected virtual void ResetEngine() => RqlRuntime.Reset();

        [UnityTest]
        public IEnumerator ARefusedArgumentSaysWhy()
        {
            var prompt = RunPrompt.CreateFromStaticMethod(_reflector, "p", null, typeof(RqlJsonTestMethods).GetMethod(nameof(RqlJsonTestMethods.Take))!);
            var asked = Task.Run(() => prompt.Run("1", JsonSerializer.Deserialize<Dictionary<string, JsonElement>>("{\"value\":\"nonsense\"}")));
            yield return Wait(asked);
            Assert.AreEqual(ResponseStatus.Error, asked.Result.Status);
            StringAssert.Contains("Expected Vector3: write as [x, y, z]", asked.Result.Description);
        }

        [UnityTest]
        public IEnumerator ToolResultsWithoutABinding()
        {
            var go = New(new GameObject(), "JsonTarget");
            var tool = RunTool.CreateFromStaticMethod(_reflector, null, "give", typeof(RqlJsonTestMethods).GetMethod(nameof(RqlJsonTestMethods.Give))!);
            foreach (var (value, json) in Values().Append((go, RefJson(go))).Append((new List<Vector2> { Vector2.one }, "[{\"x\":1,\"y\":1}]")))
            {
                RqlJsonTestMethods.Returned = value;
                var called = Task.Run(() => tool.Run("1", new Dictionary<string, JsonElement>()));
                yield return Wait(called);
                Assert.AreEqual(ResponseStatus.Success, called.Result.Status, string.Concat(called.Result.Content.Select(c => c.Text)));
                Assert.AreEqual(json, called.Result.StructuredContent!["result"]!.ToJsonString());
            }
            RqlJsonTestMethods.Returned = null;
        }

        [Test]
        public void SchemasDoNotChange()
        {
            var plain = new Reflector();
            foreach (var method in typeof(EngineTypeTools).GetMethods().Where(m => m.DeclaringType == typeof(EngineTypeTools)))
            {
                var with = RunTool.CreateFromStaticMethod(_reflector, null, method.Name, method);
                var without = RunTool.CreateFromStaticMethod(plain, null, method.Name, method);
                Assert.AreEqual(without.InputSchema?.ToJsonString(), with.InputSchema?.ToJsonString(), method.Name);
                Assert.AreEqual(without.OutputSchema?.ToJsonString(), with.OutputSchema?.ToJsonString(), method.Name);
            }
        }

        [TestCase(1.23456f, "1.23456")]
        [TestCase(0.1f, "0.1")]
        [TestCase(16777217f, "16777216")]
        [TestCase(-0f, "-0")]
        [TestCase(float.MaxValue, "3.4028235E+38")]
        [TestCase(-float.MaxValue, "-3.4028235E+38")]
        [TestCase(float.Epsilon, "1E-45")]
        [TestCase(1.17549435E-38f, "1.1754944E-38")]
        [TestCase(1e10f, "1E+10")]
        public void AFloatIsTheShortestTextThatReadsBack(float value, string text)
        {
            Assert.AreEqual(text, Write(value));
            Assert.AreEqual(BitConverter.SingleToInt32Bits(value), BitConverter.SingleToInt32Bits((float)Read(text, typeof(float))!));
            Assert.AreEqual("[" + text + "]", Write(new List<float> { value }));
        }

        [TestCase(0.1, "0.1")]
        [TestCase(1.0 / 3, "0.3333333333333333")]
        [TestCase(123456789.123456789, "123456789.12345679")]
        [TestCase(-0.0, "-0")]
        [TestCase(double.MaxValue, "1.7976931348623157E+308")]
        [TestCase(double.Epsilon, "5E-324")]
        public void ADoubleIsTheShortestTextThatReadsBack(double value, string text)
        {
            Assert.AreEqual(text, Write(value));
            Assert.AreEqual(BitConverter.DoubleToInt64Bits(value), BitConverter.DoubleToInt64Bits((double)Read(text, typeof(double))!));
        }

#if UNITY_MCP_TESTS_MATHEMATICS
        static string TakeMath(global::Unity.Mathematics.float3 at, global::Unity.Mathematics.float4x4? matrix = null) => at.ToString();

        // Schemas of every swizzle took 4-5 s per tool and were a megabyte: a small schema is a fast one.
        [Test]
        public void AToolWithMathematicsTypesHasASmallSchema()
        {
            var method = typeof(RqlJsonConverterTests).GetMethod(nameof(TakeMath), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
            var tool = RunTool.CreateFromStaticMethod(CreateReflector(), null, "math", method);
            var schema = tool.InputSchema!.ToJsonString();
            StringAssert.Contains("float3 (Unity.Mathematics) as an RQL value", schema);
            Assert.Less(schema.Length, 1000, schema);
        }

        [Test]
        public void MathematicsValuesAreTheirFieldsInJson()
        {
            var at = new global::Unity.Mathematics.float3(1, 2.5f, -3);
            Assert.AreEqual("{\"x\":1,\"y\":2.5,\"z\":-3}", Write(at));
            foreach (var json in new[] { Write(at), "[1, 2.5, -3]", "\"(1, 2.5, -3)\"" }) Assert.AreEqual(at, Read(json, typeof(global::Unity.Mathematics.float3)), json);
            var cells = new global::Unity.Mathematics.int2(4, 5);
            Assert.AreEqual("{\"x\":4,\"y\":5}", Write(cells));
            Assert.AreEqual(cells, Read(Write(cells), typeof(global::Unity.Mathematics.int2)));
        }
#endif

        [Test]
        public void AnyReflectorCanOptIn()
        {
            var reflector = new Reflector();
            reflector.JsonSerializer.AddConverter(new RqlJsonConverter(RqlRuntime.Host));
            Assert.AreEqual("{\"x\":1,\"y\":2,\"z\":3}", JsonSerializer.SerializeToNode(new Vector3(1, 2, 3), reflector.JsonSerializerOptions)!.ToJsonString());
        }
    }
}
