using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace FocusTimer
{
    internal enum FocusMode { Countdown, CountUp }
    internal enum Period { Day, Week, Month }

    internal sealed class FocusInterval
    {
        public readonly DateTime StartUtc;
        public readonly TimeSpan Duration;

        public FocusInterval(DateTime startUtc, TimeSpan duration)
        {
            StartUtc = startUtc;
            Duration = duration;
        }

        public long TicksWithin(DateTime startUtc, DateTime endUtc)
        {
            long start = Math.Max(StartUtc.Ticks, startUtc.Ticks);
            long end = Math.Min(StartUtc.Ticks + Duration.Ticks, endUtc.Ticks);
            return Math.Max(0, end - start);
        }
    }

    internal sealed class FocusRecord
    {
        public readonly Guid Id;
        public readonly FocusMode Mode;
        public readonly DateTime StartUtc;
        public readonly IList<FocusInterval> Intervals;

        public FocusRecord(Guid id, FocusMode mode, DateTime startUtc, IEnumerable<FocusInterval> intervals)
        {
            Id = id;
            Mode = mode;
            StartUtc = startUtc;
            Intervals = new List<FocusInterval>(intervals).AsReadOnly();
        }

        public TimeSpan TimeWithin(DateTime startUtc, DateTime endUtc)
        {
            return TimeSpan.FromTicks(Intervals.Sum(interval => interval.TicksWithin(startUtc, endUtc)));
        }
    }

    internal sealed class FocusSession
    {
        private readonly Stopwatch clock = new Stopwatch();
        private readonly List<FocusInterval> intervals = new List<FocusInterval>();
        private readonly Guid id = Guid.NewGuid();
        private readonly DateTime startUtc = DateTime.UtcNow;
        private readonly FocusMode mode;
        private readonly TimeSpan target;
        private DateTime intervalStartUtc;
        private TimeSpan recorded;

        public FocusSession(FocusMode mode, TimeSpan target)
        {
            this.mode = mode;
            this.target = target;
            intervalStartUtc = startUtc;
            clock.Start();
        }

        public bool Running { get { return clock.IsRunning; } }
        public bool TimeIsUp { get { return mode == FocusMode.Countdown && clock.Elapsed >= target; } }

        public TimeSpan Elapsed
        {
            get
            {
                TimeSpan elapsed = clock.Elapsed;
                return mode == FocusMode.Countdown && elapsed > target ? target : elapsed;
            }
        }

        public TimeSpan DisplayTime
        {
            get { return mode == FocusMode.Countdown ? target - Elapsed : Elapsed; }
        }

        public void Pause()
        {
            if (!Running) return;

            clock.Stop();
            TimeSpan elapsed = Elapsed;
            if (elapsed > recorded)
            {
                intervals.Add(new FocusInterval(intervalStartUtc, elapsed - recorded));
                recorded = elapsed;
            }
        }

        public void Resume()
        {
            if (Running) return;

            intervalStartUtc = DateTime.UtcNow;
            clock.Start();
        }

        public FocusRecord Finish()
        {
            Pause();
            return new FocusRecord(id, mode, startUtc, intervals);
        }
    }

    internal sealed class FocusHistory
    {
        private readonly string directory;

        public FocusHistory(string directory)
        {
            this.directory = directory;
        }

        public void Save(FocusRecord record)
        {
            Directory.CreateDirectory(directory);
            string path = RecordPath(record.Id);
            if (File.Exists(path)) return;

            string temporaryPath = path + ".tmp";
            var document = new XElement("focus",
                new XAttribute("mode", record.Mode),
                new XAttribute("started", record.StartUtc.ToString("O", CultureInfo.InvariantCulture)),
                record.Intervals.Select(interval => new XElement("interval",
                    new XAttribute("started", interval.StartUtc.ToString("O", CultureInfo.InvariantCulture)),
                    new XAttribute("ticks", interval.Duration.Ticks))));

            using (var stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                document.Save(stream);
                stream.Flush(true);
            }
            File.Move(temporaryPath, path);
        }

        public void Delete(Guid id)
        {
            try { File.Delete(RecordPath(id)); }
            catch (DirectoryNotFoundException) { }
        }

        public List<FocusRecord> Read(out int unreadable)
        {
            var records = new List<FocusRecord>();
            unreadable = 0;
            if (!Directory.Exists(directory)) return records;

            foreach (string file in Directory.EnumerateFiles(directory, "*.xml"))
            {
                FocusRecord record = null;
                try { record = ReadRecord(file); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (XmlException) { }

                if (record == null) unreadable++;
                else records.Add(record);
            }
            return records;
        }

        private string RecordPath(Guid id)
        {
            return Path.Combine(directory, id.ToString("N") + ".xml");
        }

        private static FocusRecord ReadRecord(string path)
        {
            Guid id;
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out id)) return null;

            XElement root;
            using (XmlReader reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }))
            {
                root = XElement.Load(reader);
            }

            FocusMode mode;
            DateTime started;
            if (root.Name != "focus"
                || !Enum.TryParse((string)root.Attribute("mode"), out mode)
                || (mode != FocusMode.Countdown && mode != FocusMode.CountUp)
                || !ReadUtc(root, out started)) return null;

            var intervals = new List<FocusInterval>();
            foreach (XElement element in root.Elements("interval"))
            {
                DateTime intervalStart;
                long ticks;
                if (!ReadUtc(element, out intervalStart)
                    || !long.TryParse((string)element.Attribute("ticks"), NumberStyles.None, CultureInfo.InvariantCulture, out ticks)
                    || ticks <= 0 || ticks > DateTime.MaxValue.Ticks - intervalStart.Ticks) return null;

                intervals.Add(new FocusInterval(intervalStart, TimeSpan.FromTicks(ticks)));
            }
            return intervals.Count > 0 ? new FocusRecord(id, mode, started, intervals) : null;
        }

        private static bool ReadUtc(XElement element, out DateTime utc)
        {
            return DateTime.TryParseExact((string)element.Attribute("started"), "O", CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out utc);
        }
    }

    internal sealed class ReportEntry
    {
        public readonly FocusRecord Record;
        public readonly TimeSpan Duration;

        public ReportEntry(FocusRecord record, TimeSpan duration)
        {
            Record = record;
            Duration = duration;
        }
    }

    internal sealed class FocusReport
    {
        public readonly DateTime Start;
        public readonly DateTime End;
        public readonly List<ReportEntry> Entries;
        public readonly TimeSpan Total;
        public readonly TimeSpan[] Days;

        public FocusReport(DateTime anchor, Period period, IEnumerable<FocusRecord> records)
        {
            Start = PeriodStart(anchor, period);
            End = period == Period.Month ? Start.AddMonths(1) : Start.AddDays(period == Period.Week ? 7 : 1);
            DateTime startUtc = Start.ToUniversalTime();
            DateTime endUtc = End.ToUniversalTime();
            Entries = records.Select(record => new ReportEntry(record, record.TimeWithin(startUtc, endUtc)))
                .Where(entry => entry.Duration > TimeSpan.Zero)
                .OrderByDescending(entry => entry.Record.StartUtc)
                .ToList();
            Total = TimeSpan.FromTicks(Entries.Sum(entry => entry.Duration.Ticks));

            Days = new TimeSpan[(End - Start).Days];
            DateTime dayStartUtc = startUtc;
            for (int day = 0; day < Days.Length; day++)
            {
                DateTime dayEndUtc = Start.AddDays(day + 1).ToUniversalTime();
                Days[day] = TimeSpan.FromTicks(Entries.Sum(entry => entry.Record.TimeWithin(dayStartUtc, dayEndUtc).Ticks));
                dayStartUtc = dayEndUtc;
            }
        }

        public static DateTime PeriodStart(DateTime date, Period period)
        {
            DateTime day = DateTime.SpecifyKind(date.Date, DateTimeKind.Local);
            if (period == Period.Month) return day.AddDays(1 - day.Day);
            if (period == Period.Week) return day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
            return day;
        }
    }

    internal static class TimeText
    {
        public static string Clock(TimeSpan time, FocusMode mode)
        {
            long seconds = mode == FocusMode.Countdown
                ? (long)Math.Ceiling(time.TotalSeconds)
                : (long)time.TotalSeconds;
            if (seconds >= 3600) return string.Format("{0:00}:{1:00}:{2:00}", seconds / 3600, seconds / 60 % 60, seconds % 60);
            return string.Format("{0:00}:{1:00}", seconds / 60, seconds % 60);
        }

        public static string Duration(TimeSpan time)
        {
            var parts = new List<string>();
            if (time.TotalHours >= 1) parts.Add((long)time.TotalHours + " 小时");
            if (time.Minutes > 0) parts.Add(time.Minutes + " 分钟");
            if (time.Seconds > 0) parts.Add(time.Seconds + " 秒");
            if (parts.Count > 0) return string.Join(" ", parts);
            return time > TimeSpan.Zero ? "不足 1 秒" : "0 秒";
        }
    }
}
