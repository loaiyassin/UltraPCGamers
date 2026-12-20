using System;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace GamingPCDoctor.Services
{
    public class CpuBenchProgress
    {
        public string Phase { get; set; }
        public int Percent { get; set; }
        public double ElapsedSeconds { get; set; }
        public int SingleCoreScore { get; set; }
        public int MultiCoreScore { get; set; }
        public double ScalingRatio { get; set; }
        public bool IsFinished { get; set; }
        public string Rating { get; set; }
    }

    public class CpuBenchmarkService
    {
        private CancellationTokenSource _cts;
        public bool IsRunning { get; private set; }

        public void Stop()
        {
            try
            {
                if (_cts != null) _cts.Cancel();
            }
            catch { }
        }

        /// <summary>
        /// Runs a calibrated Single-Core + Multi-Core CPU Benchmark (SHA-256 + FPU + Prime workload).
        /// If durationSeconds <= 0, runs continuous Multi-Core Thermal Stress Test until Stop() is called.
        /// </summary>
        public Task<CpuBenchProgress> StartAsync(int durationSeconds, Action<CpuBenchProgress> onProgress)
        {
            Stop();
            _cts = new CancellationTokenSource();
            CancellationToken token = _cts.Token;
            IsRunning = true;

            return Task.Run(delegate
            {
                CpuBenchProgress result = new CpuBenchProgress();
                try
                {
                    int threads = Math.Max(1, Environment.ProcessorCount);
                    bool stressOnly = durationSeconds <= 0;

                    if (stressOnly)
                    {
                        Stopwatch sw = Stopwatch.StartNew();
                        long totalOps = 0;
                        Task[] workers = new Task[threads];
                        for (int i = 0; i < threads; i++)
                        {
                            int seed = i + 1;
                            workers[i] = Task.Run(delegate
                            {
                                long local = 0;
                                while (!token.IsCancellationRequested)
                                {
                                    RunWorkUnit(seed + (int)(local & 0xFF));
                                    local++;
                                    Interlocked.Increment(ref totalOps);
                                }
                            });
                        }

                        while (!token.IsCancellationRequested)
                        {
                            Thread.Sleep(400);
                            double sec = Math.Max(0.2, sw.Elapsed.TotalSeconds);
                            int mcScore = (int)Math.Round((totalOps / sec) * 0.22);
                            result.Phase = "Multi-Core Stress Test";
                            result.ElapsedSeconds = Math.Round(sec, 1);
                            result.MultiCoreScore = mcScore;
                            result.Percent = 100;
                            if (onProgress != null) onProgress(Clone(result));
                        }
                        Task.WaitAll(workers);
                        result.IsFinished = true;
                        result.Rating = RateMultiScore(result.MultiCoreScore);
                        if (onProgress != null) onProgress(Clone(result));
                        return result;
                    }

                    // Phase 1: Single-Core Benchmark (25% of total duration, min 5 sec)
                    double singleDur = Math.Max(5.0, durationSeconds * 0.25);
                    double multiDur = Math.Max(10.0, durationSeconds - singleDur);
                    Stopwatch totalSw = Stopwatch.StartNew();

                    long singleOps = 0;
                    Stopwatch sw1 = Stopwatch.StartNew();
                    Task singleWorker = Task.Run(delegate
                    {
                        while (!token.IsCancellationRequested && sw1.Elapsed.TotalSeconds < singleDur)
                        {
                            RunWorkUnit(42 + (int)(singleOps & 0xFF));
                            Interlocked.Increment(ref singleOps);
                        }
                    });

                    while (!singleWorker.IsCompleted && !token.IsCancellationRequested)
                    {
                        Thread.Sleep(250);
                        double sec1 = Math.Max(0.2, sw1.Elapsed.TotalSeconds);
                        result.Phase = "Single-Core";
                        result.ElapsedSeconds = Math.Round(totalSw.Elapsed.TotalSeconds, 1);
                        result.SingleCoreScore = (int)Math.Round((singleOps / sec1) * 0.22);
                        result.Percent = Math.Min(25, (int)((sec1 / singleDur) * 25.0));
                        if (onProgress != null) onProgress(Clone(result));
                    }
                    singleWorker.Wait();
                    double finalSec1 = Math.Max(0.2, sw1.Elapsed.TotalSeconds);
                    result.SingleCoreScore = (int)Math.Round((singleOps / finalSec1) * 0.22);

                    if (token.IsCancellationRequested)
                    {
                        result.IsFinished = true;
                        if (onProgress != null) onProgress(Clone(result));
                        return result;
                    }

                    // Phase 2: Multi-Core Benchmark (75% of total duration across all logical threads)
                    long multiOps = 0;
                    Stopwatch sw2 = Stopwatch.StartNew();
                    Task[] multiWorkers = new Task[threads];
                    for (int t = 0; t < threads; t++)
                    {
                        int tid = t + 1;
                        multiWorkers[t] = Task.Run(delegate
                        {
                            long local = 0;
                            while (!token.IsCancellationRequested && sw2.Elapsed.TotalSeconds < multiDur)
                            {
                                RunWorkUnit(tid * 17 + (int)(local & 0xFF));
                                local++;
                                Interlocked.Increment(ref multiOps);
                            }
                        });
                    }

                    while (!token.IsCancellationRequested && sw2.Elapsed.TotalSeconds < multiDur)
                    {
                        Thread.Sleep(250);
                        double sec2 = Math.Max(0.2, sw2.Elapsed.TotalSeconds);
                        result.Phase = string.Format("Multi-Core ({0} Threads)", threads);
                        result.ElapsedSeconds = Math.Round(totalSw.Elapsed.TotalSeconds, 1);
                        result.MultiCoreScore = (int)Math.Round((multiOps / sec2) * 0.22);
                        result.ScalingRatio = result.SingleCoreScore > 0 ? Math.Round((double)result.MultiCoreScore / result.SingleCoreScore, 2) : 1.0;
                        result.Percent = Math.Min(99, 25 + (int)((sec2 / multiDur) * 74.0));
                        if (onProgress != null) onProgress(Clone(result));
                    }
                    Task.WaitAll(multiWorkers);

                    double finalSec2 = Math.Max(0.2, sw2.Elapsed.TotalSeconds);
                    result.MultiCoreScore = (int)Math.Round((multiOps / finalSec2) * 0.22);
                    result.ScalingRatio = result.SingleCoreScore > 0 ? Math.Round((double)result.MultiCoreScore / result.SingleCoreScore, 2) : 1.0;
                    result.ElapsedSeconds = Math.Round(totalSw.Elapsed.TotalSeconds, 1);
                    result.Percent = 100;
                    result.IsFinished = true;
                    result.Rating = RateMultiScore(result.MultiCoreScore);
                    if (onProgress != null) onProgress(Clone(result));
                }
                finally
                {
                    IsRunning = false;
                }
                return result;
            });
        }

        private static void RunWorkUnit(int seed)
        {
            // 1. Mixed FPU Trigonometric & Matrix Operations
            double acc = seed * 0.1234567;
            for (int i = 1; i <= 1800; i++)
            {
                acc += Math.Sin(acc + i) * Math.Cos(i * 0.37) + Math.Sqrt(i * 1.13 + Math.Abs(acc));
                if (acc > 1e6) acc *= 0.0001;
            }

            // 2. Cryptographic SHA-256 Workload
            byte[] buf = new byte[512];
            buf[0] = (byte)(seed & 0xFF);
            buf[1] = (byte)(((int)acc) & 0xFF);
            using (SHA256 sha = SHA256.Create())
            {
                for (int r = 0; r < 18; r++)
                {
                    buf = sha.ComputeHash(buf);
                }
            }

            // 3. Integer Prime Sieve Check
            int primes = 0;
            for (int n = 1000 + (seed & 63); n < 1850; n += 2)
            {
                bool p = true;
                for (int d = 3; d * d <= n; d += 2)
                {
                    if (n % d == 0) { p = false; break; }
                }
                if (p) primes++;
            }
            if (primes < 0) GC.KeepAlive(buf);
        }

        private static string RateMultiScore(int score)
        {
            if (score >= 16000) return "Enthusiast / Extreme Gaming Tier";
            if (score >= 9500) return "High-End Gaming Tier";
            if (score >= 5000) return "Mid-Range Gaming Tier";
            return "Entry / Standard Tier";
        }

        private static CpuBenchProgress Clone(CpuBenchProgress s)
        {
            CpuBenchProgress c = new CpuBenchProgress();
            c.Phase = s.Phase;
            c.Percent = s.Percent;
            c.ElapsedSeconds = s.ElapsedSeconds;
            c.SingleCoreScore = s.SingleCoreScore;
            c.MultiCoreScore = s.MultiCoreScore;
            c.ScalingRatio = s.ScalingRatio;
            c.IsFinished = s.IsFinished;
            c.Rating = s.Rating;
            return c;
        }
    }
}
