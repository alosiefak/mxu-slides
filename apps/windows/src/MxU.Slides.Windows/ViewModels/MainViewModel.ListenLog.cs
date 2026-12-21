using System.Globalization;
using MxU.Slides.Assistant.Spotting;
using MxU.Slides.Audio;
using MxU.Slides.Windows.Infrastructure;

namespace MxU.Slides.Windows.ViewModels;

// What "Listen for scripture" writes in the app's log (Logs\mxu-slides-<date>.log), so that a
// problem on a Sunday can be read afterwards: when it started (engine, model, input, channels),
// when it was ready, any note or failure, every minute how it is keeping up, the passages it
// offered, how the speech worker ended (its exit code) and when it stopped.
// The sermon's own words are never written: only counts, times and the passages offered.
public sealed partial class MainViewModel
{
    private SpotterLog? spotterLog;

    /// <summary>The counts behind the log's lines for one listening, added to from several threads.</summary>
    private sealed class SpotterLog
    {
        private readonly Lock gate = new();
        private readonly DateTime started = DateTime.Now;
        private DateTime minuteStarted = DateTime.Now;
        private int lines, minuteLines, spots, minuteSpots;
        private double audio, work, minuteAudio, minuteWork, minuteLag, worstLag;
        private int lagCount, dropped;
        private double cpuSum;
        private int cpuCount;

        private static string I(FormattableString text) => FormattableString.Invariant(text);

        public void Paced(double pieceAudio, double pieceWork, int droppedSoFar)
        {
            lock (gate)
            {
                (audio, work, minuteAudio, minuteWork, dropped) = (audio + pieceAudio, work + pieceWork, minuteAudio + pieceAudio, minuteWork + pieceWork, droppedSoFar);
            }
        }

        /// <param name="lag">How long after its piece began a line arrived (seconds of sound fed since, less where it began).</param>
        public void Heard(double lag)
        {
            lock (gate)
            {
                lines++;
                minuteLines++;
                if (lag is >= 0 and < 600)
                {
                    minuteLag += lag;
                    lagCount++;
                    worstLag = Math.Max(worstLag, lag);
                }
            }
        }

        public void Spotted()
        {
            lock (gate) (spots, minuteSpots) = (spots + 1, minuteSpots + 1);
        }

        /// <summary>A reading of the CPU meter; once a minute has passed, the line for the log (else null).</summary>
        public string? Tick(double cpu)
        {
            lock (gate)
            {
                cpuSum += cpu;
                cpuCount++;
                if (DateTime.Now - minuteStarted < TimeSpan.FromMinutes(1)) return null;
                var line = I($"Listen for scripture, minute {(DateTime.Now - started).TotalMinutes:0}: {minuteLines} lines heard, {minuteSpots} passages offered")
                    + (minuteAudio > 0 ? I($", Whisper {minuteWork / minuteAudio:0.00} s of work a second ({dropped} dropped so far)") : "")
                    + (lagCount > 0 ? I($", lines {minuteLag / lagCount:0.0} s after their piece began (worst {worstLag:0.0} s)") : "")
                    + I($", CPU {cpuSum / Math.Max(1, cpuCount):0}% of one core");
                minuteStarted = DateTime.Now;
                (minuteLines, minuteSpots, minuteAudio, minuteWork, minuteLag, lagCount, worstLag, cpuSum, cpuCount) = (0, 0, 0, 0, 0, 0, 0, 0, 0);
                return line;
            }
        }

        public string Summary(TimeSpan cpuTotal)
        {
            lock (gate)
            {
                return I($"after {(DateTime.Now - started).TotalMinutes:0.0} min: {lines} lines heard, {spots} passages offered")
                    + (audio > 0 ? I($", Whisper {work / audio:0.00} s of work a second, {dropped} pieces dropped") : "")
                    + I($", {cpuTotal.TotalSeconds:0} s of processor time");
            }
        }
    }

    // The first line: what is starting, on which input.
    private void LogSpotterStart(SpeechListener ears)
    {
        var uid = Settings.SpotterInputUid;
        var device = (uid is null ? null : AudioDeviceList.InputDevice(uid)) ?? AudioDeviceList.InputDevices().FirstOrDefault();
        var engine = ears.Engine == SpeechEngine.Whisper ? $"Whisper ({Path.GetFileName(WhisperModelFile)}, {WhisperWorker.Threads} threads)" : "Windows' recognizer";
        var channels = Settings.SpotterChannel is { } one ? $"input {one} alone" : "inputs mixed";
        Log.Info($"Listen for scripture: starting {engine} on “{device?.Name ?? "no input"}” ({channels})");
    }
}
