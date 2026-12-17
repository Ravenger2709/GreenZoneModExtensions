using System;
using System.Collections.Generic;
using System.Threading;

namespace GreenZone.VehicleState.Contracts
{
    /// <summary>
    /// Thread-safe registry for discovering loaded <see cref="IVehicleStateExtension"/> providers
    /// without coupling provider and consumer plugins directly.
    /// </summary>
    public static class GreenZoneVehicleStateExtensionRegistry
    {
        private static readonly object SyncRoot = new object();
        private static readonly List<IVehicleStateExtension> Registered = new List<IVehicleStateExtension>();
        private static IReadOnlyList<IVehicleStateExtension> snapshot = Array.Empty<IVehicleStateExtension>();

        /// <summary>
        /// Registers <paramref name="extension"/> if neither the same instance nor another extension with
        /// the same <see cref="IVehicleStateExtension.ExtensionId"/> (case-insensitive) is already registered.
        /// </summary>
        internal static bool TryRegister(IVehicleStateExtension extension)
        {
            if (extension == null)
            {
                throw new ArgumentNullException(nameof(extension));
            }

            var extensionId = extension.ExtensionId?.Trim();
            if (string.IsNullOrEmpty(extensionId))
            {
                throw new ArgumentException("ExtensionId must not be null or whitespace.", nameof(extension));
            }

            lock (SyncRoot)
            {
                for (var i = 0; i < Registered.Count; i++)
                {
                    var existing = Registered[i];
                    if (ReferenceEquals(existing, extension))
                    {
                        return false;
                    }

                    var existingId = existing.ExtensionId?.Trim();
                    if (string.Equals(existingId, extensionId, StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }

                Registered.Add(extension);
                Volatile.Write(ref snapshot, Array.AsReadOnly(Registered.ToArray()));
                return true;
            }
        }

        /// <summary>
        /// Unregisters the exact <paramref name="extension"/> instance if currently registered.
        /// </summary>
        internal static void Unregister(IVehicleStateExtension extension)
        {
            if (extension == null)
            {
                return;
            }

            lock (SyncRoot)
            {
                var removed = false;
                for (var i = Registered.Count - 1; i >= 0; i--)
                {
                    if (ReferenceEquals(Registered[i], extension))
                    {
                        Registered.RemoveAt(i);
                        removed = true;
                    }
                }

                if (!removed)
                {
                    return;
                }

                IReadOnlyList<IVehicleStateExtension> next = Registered.Count == 0
                    ? Array.Empty<IVehicleStateExtension>()
                    : Array.AsReadOnly(Registered.ToArray());
                Volatile.Write(ref snapshot, next);
            }
        }

        /// <summary>
        /// Returns an immutable snapshot of all currently registered vehicle state extensions.
        /// </summary>
        public static IReadOnlyList<IVehicleStateExtension> GetRegistered()
        {
            return Volatile.Read(ref snapshot);
        }
    }
}
