/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2025 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System;
using System.Collections.Generic;
using com.IvanMurzak.McpPlugin.Common.Model;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests
{
    // Tool methods of every return kind, for the RQL result tests (RunToolRqlResultTests).
    public static class TestReturnTypeMethods
    {
        // Primitive types
        public static int ReturnInt() => 42;
        public static string ReturnString() => "Hello World";
        public static float ReturnFloat() => 3.14f;
        public static bool ReturnBool() => true;
        public static ResponseStatus ReturnEnum() => ResponseStatus.Success;
        public static Microsoft.Extensions.Logging.LogLevel ReturnMicrosoftLogLevel() => Microsoft.Extensions.Logging.LogLevel.Information;
        public static string? ReturnNull() => null;

        // Custom classes
        public static Person ReturnCustomClass() => new Person { Name = "John Doe", Age = 30 };

        public static Company ReturnNestedClass() => new Company
        {
            CompanyName = "Acme Corp",
            Employee = new Person { Name = "Jane Smith", Age = 28 }
        };

        // Collections
        public static List<int> ReturnList() => new List<int> { 1, 2, 3 };

        public static Dictionary<string, string> ReturnDictionary() => new Dictionary<string, string>
        {
            { "key1", "value1" },
            { "key2", "value2" }
        };

        public static int[] ReturnArray() => new int[] { 10, 20, 30, 40 };

        // Unity types
        public static Vector3 ReturnVector3() => new Vector3(1.0f, 2.0f, 3.0f);
        public static Color ReturnColor() => Color.red;
        public static Quaternion ReturnQuaternion() => Quaternion.identity;

        // ResponseCallTool
        public static ResponseCallTool ReturnResponseCallTool() => ResponseCallTool.Success("Custom Response");

        // Complex scenarios
        public static List<Person> ReturnListOfCustomObjects() => new List<Person>
        {
            new Person { Name = "Alice", Age = 25 },
            new Person { Name = "Bob", Age = 35 }
        };

        public static Dictionary<string, Person> ReturnDictionaryWithComplexValues() => new Dictionary<string, Person>
        {
            { "person1", new Person { Name = "Charlie", Age = 40 } },
            { "person2", new Person { Name = "Diana", Age = 32 } }
        };
    }

    [Serializable]
    public class Person
    {
        public string Name { get; set; } = null!;
        public int Age { get; set; }
    }

    [Serializable]
    public class Company
    {
        public string CompanyName { get; set; } = null!;
        public Person Employee { get; set; } = null!;
    }
}
