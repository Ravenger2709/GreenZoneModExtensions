using System;
using System.Collections.Generic;
using GreenZone.ModExtensions.Contracts;

namespace Rocket.API
{
    public interface IRocketPluginConfiguration
    {
        void LoadDefaults();
    }
}

namespace GreenZone.ModExtensions.Tests
{
    internal static class AssertEx
    {
        private static int checkCount;

        public static int CheckCount => checkCount;

        public static void Require(bool condition, string message)
        {
            checkCount++;
            if (!condition)
            {
                throw new InvalidOperationException("TEST FAILURE: " + message);
            }
        }

        public static void Equal<T>(T expected, T actual, string message)
        {
            checkCount++;
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new InvalidOperationException(
                    $"TEST FAILURE: {message} (expected='{expected}', actual='{actual}')");
            }
        }

        public static void BytesEqual(byte[] expected, byte[] actual, string message)
        {
            checkCount++;
            if (expected == null || actual == null || expected.Length != actual.Length)
            {
                throw new InvalidOperationException(
                    $"TEST FAILURE: {message} (length mismatch: expected={expected?.Length}, actual={actual?.Length})");
            }

            for (var i = 0; i < expected.Length; i++)
            {
                if (expected[i] != actual[i])
                {
                    throw new InvalidOperationException(
                        $"TEST FAILURE: {message} (byte[{i}] mismatch: expected={expected[i]}, actual={actual[i]})");
                }
            }
        }

        public static void Throws<TException>(Action action, string message)
            where TException : Exception
        {
            checkCount++;
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"TEST FAILURE: {message} (expected {typeof(TException).Name}, got {ex.GetType().Name}: {ex.Message})");
            }

            throw new InvalidOperationException(
                $"TEST FAILURE: {message} (expected {typeof(TException).Name}, but no exception was thrown)");
        }
    }

    internal sealed class RecordingHost : IModExtensionsHost
    {
        public RecordingHost(string pluginDirectory)
        {
            PluginDirectory = pluginDirectory;
        }

        public string PluginDirectory { get; }

        public List<(string ModuleId, string Message)> Infos { get; } = new();

        public List<(string ModuleId, string Message)> Warnings { get; } = new();

        public List<(string ModuleId, string Message, Exception Exception)> Errors { get; } = new();

        public void LogInfo(string moduleId, string message) => Infos.Add((moduleId, message));

        public void LogWarning(string moduleId, string message) => Warnings.Add((moduleId, message));

        public void LogError(string moduleId, string message, Exception ex = null) => Errors.Add((moduleId, message, ex));
    }

    internal sealed class TempDirectoryScope : IDisposable
    {
        public TempDirectoryScope(string prefix)
        {
            DirectoryPath = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "gzme-tests-" + prefix + "-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(DirectoryPath);
        }

        public string DirectoryPath { get; }

        public void Dispose()
        {
            try
            {
                if (System.IO.Directory.Exists(DirectoryPath))
                {
                    System.IO.Directory.Delete(DirectoryPath, recursive: true);
                }
            }
            catch
            {
                // Best-effort cleanup of temp test directory.
            }
        }
    }
}
