using System;
using System.IO;
using System.IO.MemoryMappedFiles;

namespace SBAB
{
    internal enum LimiterMeterState { Missing, Unreadable, Waiting, Streaming }

    internal static class LimiterTelemetry
    {
        public const string PluginFile = "SBABLimiter.dll";
        public const string UpdatedPluginFile = "SBABLimiter08.dll";
        internal const int MeterRangeDb = 24;
        internal const int MeterMaximum = MeterRangeDb * 10;
        private const int Slots = 16;
        private const int SlotBytes = 16;
        private const int ReadingOffset = 8;

        internal static LimiterMeterState Read(Guid endpoint, int revision, out double reductionDb)
        {
            string name = (revision >= 2 ? "SBABLimiter_v2_" : "SBABLimiter_v1_") +
                BitConverter.ToString(endpoint.ToByteArray()).Replace("-", string.Empty);
            LimiterMeterState global = Read("Global\\" + name, out reductionDb);
            if (global == LimiterMeterState.Streaming) return global;
            LimiterMeterState local = Read("Local\\" + name, out reductionDb);
            return (LimiterMeterState)Math.Max((int)global, (int)local);
        }

        private static LimiterMeterState Read(string name, out double reductionDb)
        {
            reductionDb = 0;
            try
            {
                using (var mapping = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read))
                using (var view = mapping.CreateViewAccessor(0, Slots * SlotBytes, MemoryMappedFileAccess.Read))
                {
                    uint now = unchecked((uint)Environment.TickCount);
                    uint maximum = 0;
                    bool active = false;
                    for (int slot = 0; slot < Slots; slot++)
                    {
                        long reading = view.ReadInt64(slot * SlotBytes + ReadingOffset);
                        uint milliDb = unchecked((uint)reading);
                        if (!IsFresh(reading, now)) continue;
                        active = true;
                        maximum = Math.Max(maximum, milliDb);
                    }
                    reductionDb = maximum / 1000.0;
                    return active ? LimiterMeterState.Streaming : LimiterMeterState.Waiting;
                }
            }
            catch (FileNotFoundException) { return LimiterMeterState.Missing; }
            catch (UnauthorizedAccessException) { return LimiterMeterState.Unreadable; }
            catch (IOException) { return LimiterMeterState.Unreadable; }
            // An outdated/undersized mapping or invalid handle must not escape
            // the WinForms meter tick and crash audio controls.
            catch (ArgumentException) { return LimiterMeterState.Unreadable; }
            catch (InvalidOperationException) { return LimiterMeterState.Unreadable; }
            catch (NotSupportedException) { return LimiterMeterState.Unreadable; }
            catch (System.Security.SecurityException) { return LimiterMeterState.Unreadable; }
        }

        internal static bool IsFresh(long reading, uint now)
        {
            return reading != 0 && unchecked(now - (uint)((ulong)reading >> 32)) <= 650 &&
                unchecked((uint)reading) <= 120000;
        }

        internal static int MeterValue(double reductionDb)
        {
            return (int)Math.Round(Math.Max(0, Math.Min(MeterRangeDb, reductionDb)) * 10);
        }
    }
}
