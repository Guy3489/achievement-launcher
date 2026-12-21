using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AchievementLauncher
{
    public class SmartPreloader
    {
        private static readonly string StatsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AchievementLauncher", "usage_stats.json");

        private Dictionary<uint, int> _usageCounts = new();
        private CancellationTokenSource? _cts;
        private readonly SemaphoreSlim _concurrency = new(2, 2); // Максимум 2 загрузки одновременно

        public SmartPreloader()
        {
            LoadStats();
        }

        private void LoadStats()
        {
            try
            {
                if (File.Exists(StatsPath))
                {
                    string json = File.ReadAllText(StatsPath);
                    _usageCounts = JsonSerializer.Deserialize<Dictionary<uint, int>>(json) ?? new();
                }
            }
            catch
            {
                _usageCounts = new();
            }
        }

        public void RecordGameOpen(uint appId)
        {
            _usageCounts[appId] = _usageCounts.TryGetValue(appId, out int count) ? count + 1 : 1;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(StatsPath)!);
                File.WriteAllText(StatsPath, JsonSerializer.Serialize(_usageCounts));
            }
            catch { }
        }

        /// <summary>
        /// Запускает фоновую предзагрузку описаний и обложек с приоритетом популярных игр
        /// </summary>
        public void StartBackgroundPreload(List<SteamGame> games, Action<SteamGame>? onGameUpdated = null)
        {
            Stop();
            _cts = new CancellationTokenSource();
            var token = _cts.Token;

            // Сортируем: сначала игры, которые открывались чаще всего, потом остальные
            var prioritized = games
                .OrderByDescending(g => _usageCounts.TryGetValue(g.AppId, out int c) ? c : 0)
                .ThenBy(g => g.Name)
                .ToList();

            _ = Task.Run(async () =>
            {
                // Небольшая пауза, чтобы окно успело полностью отрисоваться без лагов
                await Task.Delay(500, token);

                var tasks = prioritized.Select(async game =>
                {
                    if (token.IsCancellationRequested) return;

                    await _concurrency.WaitAsync(token);
                    try
                    {
                        if (token.IsCancellationRequested) return;

                        bool changed = false;

                        // 1. Проверяем и догружаем описание/разработчика/дату
                        if (!game.DetailsLoaded)
                        {
                            await SteamGameLoader.FetchGameDetailsAsync(game);
                            changed = true;
                        }

                        // 2. Проверяем и кешируем обложку на диск
                        string cachedImg = SteamGameLoader.GetCachedImagePath(game.AppId);
                        if (!File.Exists(cachedImg))
                        {
                            await SteamGameLoader.DownloadImageBytesAsync(game.AppId, game.HeaderImageUrl);
                            changed = true;
                        }

                        if (changed && !token.IsCancellationRequested)
                        {
                            onGameUpdated?.Invoke(game);
                        }

                        // Микропауза, чтобы не спамить запросами в Steam
                        await Task.Delay(120, token);
                    }
                    catch (OperationCanceledException) { }
                    catch { }
                    finally
                    {
                        _concurrency.Release();
                    }
                });

                await Task.WhenAll(tasks);
            }, token);
        }

        public void Stop()
        {
            try
            {
                _cts?.Cancel();
                _cts?.Dispose();
            }
            catch { }
            _cts = null;
        }
    }
}