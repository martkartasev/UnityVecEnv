using System;
using System.IO;
using NUnit.Framework;

namespace Scripts.VecEnv.Tests.Golden
{
    internal static class GoldenFiles
    {
        private static string Directory
        {
            get
            {
                var configured = Environment.GetEnvironmentVariable("GYMVECENV_GOLDEN_DIR");
                if (!string.IsNullOrEmpty(configured)) return configured;
#if UNITY_EDITOR
                var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(GoldenFiles).Assembly);
                if (package != null) return Path.GetFullPath(Path.Combine(package.resolvedPath, "..", "Protobuf", "golden"));
#endif
                return null;
            }
        }

        private static bool WriteRequested => Environment.GetEnvironmentVariable("GYMVECENV_WRITE_GOLDEN") == "1";

        public static void AssertMatches(string fileName, byte[] actual)
        {
            var path = PathOf(fileName);
            if (WriteRequested)
            {
                File.WriteAllBytes(path, actual);
                return;
            }

            if (!File.Exists(path)) Assert.Ignore($"Golden file {path} is missing; regenerate it with run-tests.ps1 -WriteGolden.");
            Assert.That(actual, Is.EqualTo(File.ReadAllBytes(path)), $"Serialized bytes differ from {path}.");
        }

        public static Stream Open(string fileName)
        {
            var path = PathOf(fileName);
            if (!File.Exists(path)) Assert.Ignore($"Golden file {path} is missing; the Python golden tests write it.");
            return File.OpenRead(path);
        }

        private static string PathOf(string fileName)
        {
            var directory = Directory;
            if (directory == null || !System.IO.Directory.Exists(directory))
            {
                Assert.Ignore("Golden files live in the UnityVecEnv repository's Protobuf/golden folder, which is not available here.");
            }

            return Path.Combine(directory, fileName);
        }
    }
}
