using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using SPTushonka.Common.Http;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Utils;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Radar
{
    internal static class TraderExtensions
    {
        public static async Task UpdateSupplyData(this EFT.Trading.Trader trader, IEftSession session)
        {
            try
            {
                Result<SupplyData> result = await session.GetSupplyData(trader.Id).AsManaged();
                if (result.Succeed)
                    trader._supplyData = result.Value;
                else
                    RadarPlugin.Logger.LogWarning($"Failed to download supply data for trader {trader.Id}");
            }
            catch (Exception e)
            {
                RadarPlugin.Logger.LogWarning($"Error updating supply data for trader {trader.Id}: {e}");
            }
        }
    }

    /// <summary>
    /// Live flea prices served by the optional LootValue server mod.
    /// </summary>
    /// <remarks>
    /// Nothing here ever blocks the main thread: the availability probe and every price lookup run in
    /// the background, and callers get whatever is already cached. Missing prices fall back to the
    /// ragfair price table in <see cref="ItemPricing"/>.
    /// </remarks>
    internal static class FleaPriceCache
    {
        private const string PricePath = "/LootValue/GetItemLowestFleaPrice";

        /// <summary>Cheap, always-present template used to decide whether the endpoint answers at all.</summary>
        private const string ProbeTemplateId = "5c06782b86f77426df5407d2";

        private const double CacheLifetimeSeconds = 300;

        private const int ProbePending = 0;
        private const int ProbeRunning = 1;
        private const int ProbeSucceeded = 2;
        private const int ProbeFailed = 3;

        private static readonly ConcurrentDictionary<string, CachedPrice> Cache =
            new ConcurrentDictionary<string, CachedPrice>();

        private static int _probeState = ProbePending;

        /// <summary>
        /// Whether the LootValue endpoint is answering. Kicks off the probe on first use and reports
        /// false until it lands, so the first loot scan is never stalled on the network.
        /// </summary>
        public static bool EndpointAvailable
        {
            get
            {
                if (Interlocked.CompareExchange(ref _probeState, ProbeRunning, ProbePending) == ProbePending)
                    _ = RunProbeAsync();

                return Volatile.Read(ref _probeState) == ProbeSucceeded;
            }
        }

        /// <summary>
        /// The cached price for a template, refreshing it in the background once stale.
        /// Returns null while a price has yet to arrive.
        /// </summary>
        public static double? FetchPrice(string templateId)
        {
            if (!Cache.TryGetValue(templateId, out CachedPrice cached))
            {
                _ = QueryAndCacheAsync(templateId);
                return null;
            }

            if ((DateTime.UtcNow - cached.LastUpdate).TotalSeconds > CacheLifetimeSeconds)
                _ = QueryAndCacheAsync(templateId);

            return cached.Price;
        }

        private static async Task RunProbeAsync()
        {
            double? price = await QueryAndCacheAsync(ProbeTemplateId);
            Volatile.Write(ref _probeState, price != null ? ProbeSucceeded : ProbeFailed);
        }

        private static async Task<double?> QueryAndCacheAsync(string templateId)
        {
            string response;
            try
            {
                string json = JsonSerializer.Serialize(new { templateId });
                byte[] reply = await RequestHandler.HttpClient.PostAsync(PricePath, Encoding.UTF8.GetBytes(json));
                response = Encoding.UTF8.GetString(reply);
            }
            catch (Exception)
            {
                // LootValue is optional; a missing route is the normal case, not an error worth logging.
                return null;
            }

            if (string.IsNullOrEmpty(response) || response == "null")
                return null;

            if (!double.TryParse(response, NumberStyles.Float, CultureInfo.InvariantCulture, out double price))
                return null;

            // LootValue reports a negative price for items it refuses to value.
            if (price < 0)
            {
                Cache.TryRemove(templateId, out _);
                return null;
            }

            Cache[templateId] = new CachedPrice(price);
            return price;
        }

        private readonly struct CachedPrice
        {
            public double Price { get; }
            public DateTime LastUpdate { get; }

            public CachedPrice(double price)
            {
                Price = price;
                LastUpdate = DateTime.UtcNow;
            }
        }
    }

    /// <summary>
    /// Works out what an item is worth, taking the better of the flea price and the best trader offer.
    /// </summary>
    internal sealed class ItemPricing
    {
        private readonly IEftSession _session;
        private readonly EFT.Trading.Trader[] _traders;
        private readonly Dictionary<string, int> _traderPrices = new();
        private readonly Task _loading;
        private Il2CppSystem.Collections.Generic.Dictionary<string, float>? _fleaPrices;

        public bool Ready => _loading.IsCompleted;

        public ItemPricing()
        {
            _session = ClientAppUtils.GetClientApp().GetClientBackEndSession();
            _traders = _session.Traders.ToArray();
            _loading = LoadPrices();
        }

        private async Task LoadPrices()
        {
            try
            {
                var supply = Task.WhenAll(_traders.Select(trader => trader.UpdateSupplyData(_session)));
                var flea = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _session.RagfairGetPrices(result =>
                {
                    if (result.Succeed && result.Value != null)
                        _fleaPrices = result.Value;
                    else
                        RadarPlugin.Logger.LogWarning("Failed to get ragfair price table");

                    flea.TrySetResult();
                });

                await Task.WhenAll(supply, flea.Task).WaitAsync(TimeSpan.FromSeconds(30));
            }
            catch (Exception e)
            {
                RadarPlugin.Logger.LogWarning($"Using available item prices: {e.Message}");
            }
        }

        public int GetBestPrice(Item item) => Mathf.Max(GetFleaPrice(item), GetBestTraderPrice(item));

        private int GetFleaPrice(Item item)
        {
            string templateId = item.TemplateId;
            if (FleaPriceCache.EndpointAvailable && _session.RagFair?.Available == true)
            {
                double? price = FleaPriceCache.FetchPrice(templateId);
                if (price != null)
                    return (int)price.Value;
            }

            if (_fleaPrices != null && _fleaPrices.TryGetValue(templateId, out float tablePrice))
                return (int)tablePrice;

            return -1;
        }

        private int GetBestTraderPrice(Item item)
        {
            if (_traderPrices.TryGetValue(item.Name, out int cached))
                return cached;

            switch (item.Owner?.OwnerType)
            {
                case EOwnerType.RagFair:
                case EOwnerType.Trader:
                    // Trader and flea stock is priced per stack; value a single unit instead.
                    if (item.StackObjectsCount > 1 || item.UnlimitedCount)
                    {
                        item = item.CloneItem();
                        item.StackObjectsCount = 1;
                        item.UnlimitedCount = false;
                    }
                    break;
            }

            int best = 0;
            foreach (var trader in _traders)
            {
                if (trader._supplyData == null)
                    continue;

                var offer = trader.GetUserItemPrice(item);
                if (offer == null || !offer.HasValue)
                    continue;

                var price = offer.Value;
                var currency = price.CurrencyId;
                double rate = 1;
                if (currency != null && currency.HasValue &&
                    !trader.CurrencyCourses.TryGetValue(currency.Value, out rate))
                    continue;

                best = Math.Max(best, (int)(price.Amount * rate));
            }

            _traderPrices[item.Name] = best;
            return best;
        }
    }
}
