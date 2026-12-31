/*
┌─────────────────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)                        │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-AI-ParticleSystem) │
│  Copyright (c) 2026 Ivan Murzak                                             │
│  Licensed under the MIT License.                                            │
│  See the LICENSE file in the project root for more information.             │
└─────────────────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using NUnit.Framework;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests.Rql.Particles
{
    using ParticleSystem = UnityEngine.ParticleSystem;

    public class UnityEngine_ParticleSystem_TextureSheetAnimationModule_AdapterTests : ParticleTestBase
    {
        private Texture2D _texture = null!;
        private Sprite _sprite = null!;

        [SetUp]
        public void AddSprite()
        {
            _texture = new Texture2D(4, 4);
            _sprite = Sprite.Create(_texture, new Rect(0, 0, 4, 4), Vector2.zero);
            _sprite.name = "Frame";
        }

        [TearDown]
        public void DestroySprite()
        {
            UnityEngine.Object.DestroyImmediate(_sprite);
            UnityEngine.Object.DestroyImmediate(_texture);
        }

        /// <summary>A new particle system has one empty slot: it is left out, and a sprite does not land behind it.</summary>
        [Test]
        public void SpritesAreReadAndWritten()
        {
            Assert.AreEqual("[]", Cell(Q(P + " | select textureSheetAnimation.sprites")));
            var other = new GameObject("Holder").AddComponent<ParticleSystem>();
            other.textureSheetAnimation.AddSprite(_sprite);
            AssertOk(M(P + " and gameObject.name == \"Sparks\" | set textureSheetAnimation.mode = \"Sprites\", textureSheetAnimation.sprites = " +
                "unity.find(\"Holder\").components[1].textureSheetAnimation.sprites"));
            Assert.AreEqual(1, Ps.textureSheetAnimation.spriteCount);
            Assert.AreSame(_sprite, Ps.textureSheetAnimation.GetSprite(0));
        }
    }
}
