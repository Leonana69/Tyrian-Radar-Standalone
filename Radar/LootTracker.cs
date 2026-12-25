using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Radar
{
    /// <summary>
    /// Decides which containers and loose items are worth a blip, keeps them in a quadtree, and works
    /// out which of them are close enough to draw on each sweep.
    /// </summary>
    internal sealed class LootTracker
    {
        /// <summary>Item owners whose root item starts with this id are player inventories.</summary>
        private const string PlayerInventoryPrefix = "55d7217a4bdc2d86028b456d";

        /// <summary>Drawers legitimately sit at identical positions, so they skip de-duplication.</summary>
        private const string DrawerPrefix = "578f87b7245977356274f2cd";

        /// <summary>Padding added around the sampled loot bounds when sizing the quadtree, in metres.</summary>
        private const float BoundsPaddingX = 5f;
        private const float BoundsPaddingZ = 2f;

        private readonly GameWorld _gameWorld;
        private readonly Player _player;
        private readonly Il2CppSystem.Collections.Generic.IReadOnlyDictionary<MongoID, EWishlistGroup>? _wishlist;

        private readonly Dictionary<string, BlipOther> _blips = new Dictionary<string, BlipOther>();

        private ItemPricing? _pricing;
        private bool _waitingForPrices;
        private readonly Dictionary<string, Action> _unsubscribe = new();

        // IL2CPP can share native generic method bodies across dictionary instantiations.
        // Observe only this world's loose loot instead of patching DictionaryListHydra.Add/Remove.
        private int _lootVersion;
        private HashSet<string> _loose = new();
        private HashSet<string> _nextLoose = new();

        private Quadtree? _tree;

        // Double buffered so a sweep does not allocate once the lists have grown.
        private List<BlipOther> _visible = new List<BlipOther>();
        private List<BlipOther> _previouslyVisible = new List<BlipOther>();
        private readonly HashSet<BlipOther> _visibleSet = new HashSet<BlipOther>();
        private readonly List<BlipOther> _toHide = new List<BlipOther>();

        private float _lastScanTime;

        public LootTracker(GameWorld gameWorld, Player player)
        {
            _gameWorld = gameWorld;
            _player = player;
            _wishlist = player.Profile?.WishlistManager?.GetWishlist();
        }

        /// <summary>Rescans every item owner in the world and rebuilds the spatial index.</summary>
        public void Rebuild()
        {
            Clear();
            try
            {
                _pricing ??= new ItemPricing();
            }
            catch (Exception e)
            {
                RadarPlugin.Logger.LogWarning($"Could not initialize loot prices: {e}");
                return;
            }

            _waitingForPrices = !_pricing.Ready;
            if (_waitingForPrices) return;

            float xMin = float.MaxValue, xMax = float.MinValue;
            float zMin = float.MaxValue, zMax = float.MinValue;

            // Reverse order keeps the last owner registered at a shared position, matching the game's
            // own draw order for stacked containers.
            var seenPositions = new HashSet<Vector3>();
            foreach (var entry in _gameWorld.ItemOwners.Reverse())
            {
                IItemOwner owner = entry.Key;
                Transform transform = entry.Value.Transform;

                Item rootItem = owner.RootItem;
                if (transform == null || rootItem == null || rootItem.Name.StartsWith(PlayerInventoryPrefix))
                    continue;

                if (!owner.ContainerName.StartsWith(DrawerPrefix) && !seenPositions.Add(transform.position))
                    continue;

                string id = owner.ID;
                Add(id, rootItem, transform);

                if (rootItem.IsContainer && !_unsubscribe.ContainsKey(id))
                {
                    // Keep the native delegates so they can be detached on rebuild or raid exit.
                    Il2CppSystem.Action<AddItemEventArgs> added =
                        new Action<AddItemEventArgs>(_ => RefreshContainer(id, rootItem, transform));
                    Il2CppSystem.Action<RemoveItemEventArgs> removed =
                        new Action<RemoveItemEventArgs>(_ => RefreshContainer(id, rootItem, transform));
                    owner.add_AddItemEvent(added);
                    owner.add_RemoveItemEvent(removed);
                    _unsubscribe[id] = () =>
                    {
                        owner.remove_AddItemEvent(added);
                        owner.remove_RemoveItemEvent(removed);
                    };
                }

                Vector3 position = transform.position;
                xMin = Mathf.Min(xMin, position.x);
                xMax = Mathf.Max(xMax, position.x);
                zMin = Mathf.Min(zMin, position.z);
                zMax = Mathf.Max(zMax, position.z);
            }

            SyncLooseLoot(initial: true);
            if (xMin > xMax)
                xMin = xMax = zMin = zMax = 0;

            _tree = new Quadtree(Rect.MinMaxRect(
                xMin - BoundsPaddingX, zMin - BoundsPaddingZ,
                xMax + BoundsPaddingX, zMax + BoundsPaddingZ));

            foreach (BlipOther blip in _blips.Values)
                _tree.Insert(blip);

            // Show the new set on the next frame rather than waiting out a full scan interval.
            _lastScanTime = float.NegativeInfinity;
        }

        /// <summary>Registers an item if it clears the value or wishlist filter.</summary>
        private void Add(string id, Item item, Transform transform)
        {
            if (item.Name.StartsWith(PlayerInventoryPrefix))
                return;

            bool wishlisted = RadarConfig.WishlistLootEnabled.Value && IsWishlisted(item);
            bool valuable = RadarConfig.LootEnabled.Value && IsValuable(item);
            if (!wishlisted && !valuable)
                return;

            // Re-registering the same id would otherwise strand the previous blip's GameObject.
            Remove(id);

            var blip = new BlipOther(id, transform, wishlisted ? BlipKind.WishlistLoot : BlipKind.Loot);
            _blips[id] = blip;
            _tree?.Insert(blip);
        }

        private void Remove(string id)
        {
            if (!_blips.TryGetValue(id, out var blip))
                return;

            _blips.Remove(id);
            _tree?.Remove(new Vector2(blip.TargetPosition.x, blip.TargetPosition.z), id);
            blip.DestroyBlip();
        }

        private void SyncLooseLoot(bool initial = false)
        {
            var items = _gameWorld.LootItems._iteration;
            if (!initial && _lootVersion == items._version)
                return;

            _lootVersion = items._version;
            _nextLoose.Clear();
            foreach (LootItem loot in items)
            {
                if (loot == null) continue;
                string id = loot.ItemOwner?.ID ?? loot.ItemId;
                if (string.IsNullOrEmpty(id)) continue;

                _nextLoose.Add(id);
                if (!initial && !_loose.Contains(id) && loot.Item != null && loot.TrackableTransform != null)
                    Add(id, loot.Item, loot.TrackableTransform);
            }

            foreach (string id in _loose)
            {
                if (_nextLoose.Contains(id)) continue;
                if (_unsubscribe.Remove(id, out var unsubscribe))
                    unsubscribe();
                Remove(id);
            }

            (_nextLoose, _loose) = (_loose, _nextLoose);
        }

        public void Clear()
        {
            _waitingForPrices = false;
            foreach (var unsubscribe in _unsubscribe.Values)
                unsubscribe();
            _unsubscribe.Clear();
            _loose.Clear();
            _nextLoose.Clear();

            foreach (BlipOther blip in _blips.Values)
                blip.DestroyBlip();

            _blips.Clear();
            _tree?.Clear();
            _tree = null;

            _visible.Clear();
            _previouslyVisible.Clear();
            _visibleSet.Clear();
            _toHide.Clear();
        }

        /// <summary>
        /// Re-queries which loot is in range. Runs on its own timer so it stays on the scan interval
        /// even when Fire Mode drives the player sweep at a much higher rate.
        /// </summary>
        public void Tick()
        {
            if (_waitingForPrices && _pricing!.Ready)
                Rebuild();

            if (_tree == null || Time.time - _lastScanTime < RadarConfig.ScanInterval.Value)
                return;

            _lastScanTime = Time.time;
            SyncLooseLoot();

            (_previouslyVisible, _visible) = (_visible, _previouslyVisible);
            _visible.Clear();

            Vector3 position = _player.Transform.position;
            _tree.QueryRange(new Vector2(position.x, position.z), RadarConfig.OuterRange.Value, _visible);

            _visibleSet.Clear();
            foreach (BlipOther blip in _visible)
                _visibleSet.Add(blip);

            _toHide.Clear();
            foreach (BlipOther blip in _previouslyVisible)
            {
                if (!_visibleSet.Contains(blip))
                    _toHide.Add(blip);
            }
        }

        public void Render()
        {
            // Blips that just left range still need a frame to clear themselves off the face.
            foreach (BlipOther blip in _toHide)
                blip.Update();

            foreach (BlipOther blip in _visible)
                blip.Update();
        }

        private void RefreshContainer(string id, Item root, Transform transform)
        {
            if (transform == null) return;

            bool wishlisted = RadarConfig.WishlistLootEnabled.Value && IsWishlisted(root);
            if (!wishlisted && !IsValuable(root))
                Remove(id);
            else if (_blips.TryGetValue(id, out var blip))
                blip.SetKind(wishlisted ? BlipKind.WishlistLoot : BlipKind.Loot);
            else
                Add(id, root, transform);
        }

        /// <summary>True when the item - or anything inside it - beats the configured price threshold.</summary>
        private bool IsValuable(Item item)
        {
            if (!item.IsContainer)
                return PriceOf(item) > RadarConfig.LootThreshold.Value;

            int best = 0;
            foreach (Item subItem in item.GetAllItems())
                best = Mathf.Max(best, PriceOf(subItem));

            return best > RadarConfig.LootThreshold.Value;
        }

        private int PriceOf(Item item)
        {
            int price = _pricing!.GetBestPrice(item);
            if (!RadarConfig.LootValuePerSlot.Value)
                return price;

            var cellSize = item.CalculateCellSize();
            int slots = cellSize.X * cellSize.Y;
            return slots > 0 ? price / slots : price;
        }

        private bool IsWishlisted(Item item)
        {
            if (_wishlist == null)
                return false;

            if (!item.IsContainer)
                return IsTemplateWishlisted(item.TemplateId);

            foreach (Item subItem in item.GetAllItems())
            {
                if (IsTemplateWishlisted(subItem.TemplateId))
                    return true;
            }

            return false;
        }

        private bool IsTemplateWishlisted(MongoID templateId) =>
            _wishlist!.TryGetValue(templateId, out EWishlistGroup group) && group == EWishlistGroup.Other;
    }
}
