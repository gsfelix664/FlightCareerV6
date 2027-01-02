using System;
using System.IO;
using FlightCareer.UI.Services;
using Xunit;

namespace FlightCareer.TestPilot.Tests
{
    public sealed class WindowPositionStoreTests
    {
        private static string NewTempPath() =>
            Path.Combine(Path.GetTempPath(), $"fc-winpos-{Guid.NewGuid():N}.json");

        private static void Cleanup(string path)
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void Save_AfterSaveMode_PreservesMode()
        {
            string path = NewTempPath();
            try
            {
                var store = new WindowPositionStore(path);
                store.SaveMode("hud", "Tablet");
                store.Save("hud", 120.4, 80.6);

                var reloaded = new WindowPositionStore(path);
                Assert.True(reloaded.TryGet("hud", out var pos));
                Assert.Equal(120.4, pos.X);
                Assert.Equal(80.6, pos.Y);
                Assert.True(reloaded.TryGetMode("hud", out var mode));
                Assert.Equal("Tablet", mode);
            }
            finally
            {
                Cleanup(path);
            }
        }

        [Fact]
        public void SaveMode_AfterSave_PreservesPosition()
        {
            string path = NewTempPath();
            try
            {
                var store = new WindowPositionStore(path);
                store.Save("hud", 250, 90);
                store.SaveMode("hud", "Compact");

                var reloaded = new WindowPositionStore(path);
                Assert.True(reloaded.TryGet("hud", out var pos));
                Assert.Equal(250, pos.X);
                Assert.Equal(90, pos.Y);
                Assert.True(reloaded.TryGetMode("hud", out var mode));
                Assert.Equal("Compact", mode);
            }
            finally
            {
                Cleanup(path);
            }
        }

        [Fact]
        public void LegacyJsonWithoutMode_LoadsPositionAndReportsNoMode()
        {
            string path = NewTempPath();
            try
            {
                File.WriteAllText(path, """{ "hud": { "left": 45, "top": 60 } }""");

                var store = new WindowPositionStore(path);
                Assert.True(store.TryGet("hud", out var pos));
                Assert.Equal(45, pos.X);
                Assert.Equal(60, pos.Y);
                Assert.False(store.TryGetMode("hud", out _));
            }
            finally
            {
                Cleanup(path);
            }
        }

        [Fact]
        public void SaveModeOnly_DoesNotCreateFakeZeroPosition()
        {
            string path = NewTempPath();
            try
            {
                var store = new WindowPositionStore(path);
                store.SaveMode("hud", "Tablet");

                Assert.False(store.TryGet("hud", out _));
                Assert.True(store.TryGetMode("hud", out var mode));
                Assert.Equal("Tablet", mode);

                var reloaded = new WindowPositionStore(path);
                Assert.False(reloaded.TryGet("hud", out _));
                Assert.True(reloaded.TryGetMode("hud", out var reloadedMode));
                Assert.Equal("Tablet", reloadedMode);
            }
            finally
            {
                Cleanup(path);
            }
        }
    }
}
