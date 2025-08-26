using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AOSharp.Common.GameData;
using AOSharp.Core;
using AOSharp.Core.Inventory;
using AOSharp.Core.Movement;
using AOSharp.Core.UI;

namespace DynaHunter
{
    public class DynaHunter : AOPluginEntry
    {
        // Loot log since injection
        private List<string> _lootLog = new List<string>();

        // Tracks open containers (bags, backpacks, etc.)
        private Dictionary<int, Container> OpenContainers = new Dictionary<int, Container>();

        // Original fields
        private static readonly List<Vector3> DynaCampCoords = new List<Vector3>
        {
            new Vector3(1484f, 19.4f, 640.7f),
            new Vector3(900.8f, 10f, 740.7f),
            new Vector3(461.2f, 13.4f, 778.7f),
            new Vector3(822.7f, 8.4f, 1341.5f),
            new Vector3(580.2f, 34.2f, 1819.7f),
            new Vector3(821f, 5.5f, 1940.1f),
            new Vector3(381.1f, 36.9f, 2258.6f),
            new Vector3(1501.6f, 1.6f, 2112.9f),
            new Vector3(1659.7f, 2f, 1777.9f),
            new Vector3(1701f, 3.5f, 1378.3f),
            new Vector3(1742.6f, 6.1f, 1072.4f),
            new Vector3(1702.4f, 5.8f, 551.3f),
            new Vector3(2299.5f, 11.4f, 1259.2f),
            new Vector3(2382.3f, 13.9f, 1459f),
            new Vector3(2499.2f, 11.3f, 2130.4f),
            new Vector3(2193.7f, 15.2f, 2516.5f),
            new Vector3(2119.4f, 4.3f, 2978.5f),
            new Vector3(1702f, 10.1f, 2577.9f)
        };

        private int _currentCamp = -1;
        private float _campRadius = 45f;
        private float _dynaCheckInterval = 2f;
        private float _dynaCheckTimer = 0f;
        private float _campTimeout = 12f;
        private float _campTimer = 0f;
        private bool _isTraveling = false;
        private bool _waitingAtCamp = false;
        private float _delayTimer = -1f;
        private Action _delayedAction = null;
        private bool _isRunning = false;
        private bool _isPaused = false;
        private Dictionary<int, DateTime> _campVisitTimes = new Dictionary<int, DateTime>();
        private SimpleChar _currentTargetDyna = null;
        private bool _waitingForDynaDeath = false;
        private float _lootWaitTimer = 0f;
        private bool _lootWaiting = false;
        private List<DynaDropLogEntry> _dynaDropLog = new List<DynaDropLogEntry>();
        private Vector3 _lastPosition = Vector3.Zero;
        private float _stuckTimer = 0f;
        private float _stuckCheckInterval = 2f;
        private float _stuckThreshold = 1.5f;
        private UnstuckPhase _unstuckPhase = UnstuckPhase.None;
        private float _unstuckTimer = 0f;
        private float _unstuckBackwardsDuration = 3f;
        private float _unstuckRightDuration = 5f;
        private Vector3 _lastEtaPosition = Vector3.Zero;
        private float _lastEtaCheckTime = 0f;
        private float _currentSpeed = 5.5f;
        private float _etaSeconds = -1f;
        private float _lastEtaAnnounce = 0f;
        private List<string> _lastBagItemNames = new List<string>();
        private string _lastKilledDynaName = "";

        public override void Run(string pluginDir)
        {
            Chat.RegisterCommand("Dyna", new Action<string, string[], ChatWindow>(OnCommand));
            Game.OnUpdate = (EventHandler<float>)Delegate.Combine(Game.OnUpdate, new EventHandler<float>(OnUpdate));
            Inventory.ContainerOpened += OnContainerOpened;
            Chat.WriteLine("<color=#00FFFF>DynaHunter loaded. Commands: /dyna start, /dyna stop, /dyna break, /dyna droplog, /dyna log</color>", ChatColor.Gold);
        }

        private void OnContainerOpened(object sender, Container container)
        {
            if (!OpenContainers.ContainsKey(container.Identity.Instance))
                OpenContainers[container.Identity.Instance] = container;
        }

        private void OnCommand(string command, string[] args, ChatWindow chatWindow)
        {
            if (args.Length != 0)
            {
                string a = args[0].ToLower();
                if (a == "start")
                {
                    if (!this._isRunning)
                    {
                        this._isRunning = true;
                        this._isPaused = false;
                        this._currentCamp = -1;
                        this._isTraveling = false;
                        this._waitingAtCamp = false;
                        this._delayTimer = -1f;
                        this._delayedAction = null;
                        this._campVisitTimes.Clear();
                        this._currentTargetDyna = null;
                        this._waitingForDynaDeath = false;
                        this._lootWaiting = false;
                        this._lastPosition = DynelManager.LocalPlayer.Position;
                        this._stuckTimer = 0f;
                        this._unstuckPhase = UnstuckPhase.None;
                        this._unstuckTimer = 0f;
                        this._currentSpeed = 5.5f;
                        this._lastEtaCheckTime = 0f;
                        this._lastEtaPosition = DynelManager.LocalPlayer.Position;
                        this._etaSeconds = -1f;
                        this._lastEtaAnnounce = 0f;
                        this._dynaDropLog.Clear();
                        Chat.WriteLine("<color=#00FFFF>DynaHunter started! Running to least recently visited camp.</color>", ChatColor.Gold);
                        this.MoveToLeastRecentlyVisitedCamp();
                    }
                    else if (this._isPaused)
                    {
                        this._isPaused = false;
                        Chat.WriteLine("<color=#00FFFF>DynaHunter resumed!</color>", ChatColor.Gold);
                    }
                    else
                    {
                        Chat.WriteLine("<color=#00FFFF>DynaHunter is already running!</color>", ChatColor.Gold);
                    }
                }
                else if (a == "stop")
                {
                    if (this._isRunning)
                    {
                        this._isRunning = false;
                        this._isPaused = false;
                        this._isTraveling = false;
                        this._waitingAtCamp = false;
                        this._delayTimer = -1f;
                        this._delayedAction = null;
                        this._unstuckPhase = DynaHunter.UnstuckPhase.None;
                        this._unstuckTimer = 0f;
                        this._etaSeconds = -1f;
                        this._lastEtaAnnounce = 0f;
                        Chat.WriteLine("<color=#00FFFF>DynaHunter stopped.</color>", ChatColor.Gold);
                    }
                    else
                    {
                        Chat.WriteLine("<color=#00FFFF>DynaHunter is not running.</color>", ChatColor.Gold);
                    }
                }
                else if (a == "break")
                {
                    if (this._isRunning && !this._isPaused)
                    {
                        this._isPaused = true;
                        this._isTraveling = false;
                        this._waitingAtCamp = false;
                        this._unstuckPhase = DynaHunter.UnstuckPhase.None;
                        this._unstuckTimer = 0f;
                        this._etaSeconds = -1f;
                        this._lastEtaAnnounce = 0f;
                        Chat.WriteLine("<color=#00FFFF>DynaHunter paused. Use /Dyna start to resume.</color>", ChatColor.Gold);
                    }
                    else if (this._isPaused)
                    {
                        Chat.WriteLine("<color=#00FFFF>DynaHunter is already paused. Use /Dyna start to resume.</color>", ChatColor.Gold);
                    }
                    else
                    {
                        Chat.WriteLine("<color=#00FFFF>DynaHunter is not running.</color>", ChatColor.Gold);
                    }
                }
                else if (a == "droplog")
                {
                    string text = System.IO.Path.Combine(Environment.CurrentDirectory, "DynaDropLog.txt");
                    try
                    {
                        using (StreamWriter streamWriter = new StreamWriter(text, false))
                        {
                            foreach (DynaHunter.DynaDropLogEntry dynaDropLogEntry in this._dynaDropLog)
                            {
                                string arg = (dynaDropLogEntry.DropNames.Count > 0) ? string.Join(", ", dynaDropLogEntry.DropNames) : "(no drops detected)";
                                streamWriter.WriteLine(string.Format("{0:yyyy-MM-dd HH:mm:ss} : {1} => {2}", dynaDropLogEntry.TimeKilled, dynaDropLogEntry.DynaName, arg));
                            }
                        }
                        Chat.WriteLine("<color=#00FFFF>Dyna drop log saved to " + text + "</color>", ChatColor.Gold);
                        int count = this._dynaDropLog.Count;
                        for (int i = Math.Max(0, count - 3); i < count; i++)
                        {
                            DynaHunter.DynaDropLogEntry dynaDropLogEntry2 = this._dynaDropLog[i];
                            string arg2 = (dynaDropLogEntry2.DropNames.Count > 0) ? string.Join(", ", dynaDropLogEntry2.DropNames) : "(no drops detected)";
                            Chat.WriteLine(string.Format("<color=#00FF80>{0:yyyy-MM-dd HH:mm:ss} : {1} => {2}</color>", dynaDropLogEntry2.TimeKilled, dynaDropLogEntry2.DynaName, arg2), ChatColor.Gold);
                        }
                    }
                    catch (Exception ex)
                    {
                        Chat.WriteLine("<color=#FF0000>Failed to write droplog: " + ex.Message + "</color>", ChatColor.Gold);
                    }
                }
                // Show all loot since injection
                else if (a == "log")
                {
                    if (_lootLog.Count == 0)
                    {
                        Chat.WriteLine("<color=#00FFFF>No loot logged yet.</color>", ChatColor.Gold);
                    }
                    else
                    {
                        Chat.WriteLine("<color=#00FFFF>All looted items since program injected:</color>", ChatColor.Gold);
                        foreach (var entry in _lootLog)
                        {
                            Chat.WriteLine($"<color=#00FF80>{entry}</color>", ChatColor.Gold);
                        }
                    }
                }
                else
                {
                    Chat.WriteLine("<color=#00FFFF>Usage: /dyna start | /dyna stop | /dyna break | /dyna droplog | /dyna log</color>", ChatColor.Gold);
                }
            }
            else
            {
                Chat.WriteLine("<color=#00FFFF>Usage: /dyna start | /dyna stop | /dyna break | /dyna droplog | /dyna log</color>", ChatColor.Gold);
            }
        }

        // Loot logging helper
        private void LogLoot(List<string> newLoot)
        {
            if (newLoot.Count == 0)
            {
                Chat.WriteLine("<color=#00FFFF>No loot detected for this kill.</color>", ChatColor.Gold);
                return;
            }
            foreach (var item in newLoot)
            {
                string logEntry = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} : Looted {item}";
                _lootLog.Add(logEntry);
                string filePath = System.IO.Path.Combine(Environment.CurrentDirectory, "DynaLootLog.txt");
                try
                {
                    File.AppendAllText(filePath, logEntry + Environment.NewLine);
                }
                catch (Exception ex)
                {
                    Chat.WriteLine($"<color=#FF0000>Failed to write loot log: {ex.Message}</color>", ChatColor.Gold);
                }
            }
        }

        /// <summary>
        /// Recursively collect all item names in inventory and open containers (including containers inside containers).
        /// </summary>
        private List<string> GetInventoryItemNames()
        {
            List<string> itemNames = new List<string>();

            // Scan main inventory
            foreach (Item item in Inventory.Items)
            {
                if (item != null && item.UniqueIdentity.Type != IdentityType.Container && !string.IsNullOrEmpty(item.Name))
                    itemNames.Add(item.Name);
                else if (item != null && item.UniqueIdentity.Type == IdentityType.Container && OpenContainers.ContainsKey(item.UniqueIdentity.Instance))
                {
                    var container = OpenContainers[item.UniqueIdentity.Instance];
                    itemNames.AddRange(GetItemsInContainerRecursive(container));
                }
            }

            return itemNames;
        }

        // Recursively scan a container and any containers within it
        private List<string> GetItemsInContainerRecursive(Container container)
        {
            List<string> names = new List<string>();

            foreach (var item in container.Items)
            {
                if (item != null && !string.IsNullOrEmpty(item.Name))
                {
                    if (item.UniqueIdentity.Type != IdentityType.Container)
                    {
                        names.Add(item.Name);
                    }
                    else if (OpenContainers.ContainsKey(item.UniqueIdentity.Instance))
                    {
                        var innerContainer = OpenContainers[item.UniqueIdentity.Instance];
                        names.AddRange(GetItemsInContainerRecursive(innerContainer));
                    }
                }
            }

            return names;
        }

        private void OnUpdate(object s, float deltaTime)
        {
            if (!this._isRunning || this._isPaused)
                return;

            if (this._isTraveling)
            {
                float num = (float)TimeSpan.FromTicks(DateTime.UtcNow.Ticks).TotalSeconds;
                if (this._lastEtaCheckTime > 0f)
                {
                    float num2 = num - this._lastEtaCheckTime;
                    float num3 = Vector3.Distance(DynelManager.LocalPlayer.Position, this._lastEtaPosition);
                    if (num2 > 0.2f)
                    {
                        this._currentSpeed = num3 / num2;
                        this._lastEtaCheckTime = num;
                        this._lastEtaPosition = DynelManager.LocalPlayer.Position;
                    }
                }
                else
                {
                    this._lastEtaCheckTime = num;
                    this._lastEtaPosition = DynelManager.LocalPlayer.Position;
                }
            }

            if (this._isTraveling && this._currentCamp >= 0 && this._currentCamp < DynaHunter.DynaCampCoords.Count)
            {
                float num4 = Vector3.Distance(DynelManager.LocalPlayer.Position, DynaHunter.DynaCampCoords[this._currentCamp]);
                float num5 = (this._currentSpeed > 0.1f) ? this._currentSpeed : 5.5f;
                float etaSeconds = num4 / num5;
                this._etaSeconds = etaSeconds;
                this._lastEtaAnnounce += deltaTime;
                if (this._lastEtaAnnounce > 5f)
                {
                    Chat.WriteLine(string.Format("ETA to camp {0}: {1} seconds (distance {2}m, speed {3}m/s)",
                        this._currentCamp + 1,
                        Math.Round((double)this._etaSeconds, 1),
                        Math.Round((double)num4, 1),
                        Math.Round((double)num5, 1)
                    ), ChatColor.Gold);
                    this._lastEtaAnnounce = 0f;
                }
            }

            if (this._delayTimer > 0f)
            {
                this._delayTimer -= deltaTime;
                if (this._delayTimer <= 0f && this._delayedAction != null)
                {
                    this._delayedAction();
                    this._delayedAction = null;
                }
            }

            if (this._unstuckPhase > DynaHunter.UnstuckPhase.None)
            {
                this._unstuckTimer += deltaTime;
                float num6 = 0f;
                bool flag9 = false;
                PropertyInfo property = typeof(SimpleChar).GetProperty("Rotation");
                if (property != null)
                {
                    try
                    {
                        num6 = (float)property.GetValue(DynelManager.LocalPlayer);
                        flag9 = true;
                    }
                    catch
                    {
                        flag9 = false;
                    }
                }
                if (this._unstuckPhase == DynaHunter.UnstuckPhase.Backwards)
                {
                    Vector3 v = flag9
                        ? new Vector3((float)(-(float)Math.Sin((double)num6)), 0f, (float)(-(float)Math.Cos((double)num6)))
                        : new Vector3(0f, 0f, -1f);

                    Vector3 destination = DynelManager.LocalPlayer.Position + v * 5f;
                    MovementController.Instance.SetDestination(destination);

                    if (this._unstuckTimer >= this._unstuckBackwardsDuration)
                    {
                        this._unstuckPhase = DynaHunter.UnstuckPhase.Right;
                        this._unstuckTimer = 0f;
                        Chat.WriteLine("Unstuck phase: moving right for 5 seconds...", ChatColor.Gold);
                    }
                }
                else if (this._unstuckPhase == DynaHunter.UnstuckPhase.Right)
                {
                    Vector3 v2 = flag9
                        ? this.RotateVector(new Vector3(0f, 0f, 1f), num6 + 1.5707964f)
                        : new Vector3(1f, 0f, 0f);

                    Vector3 destination2 = DynelManager.LocalPlayer.Position + v2 * 5f;
                    MovementController.Instance.SetDestination(destination2);

                    if (this._unstuckTimer >= this._unstuckRightDuration)
                    {
                        this._unstuckPhase = DynaHunter.UnstuckPhase.None;
                        this._unstuckTimer = 0f;
                        Chat.WriteLine("Unstuck complete, resuming camp travel.", ChatColor.Gold);
                        MovementController.Instance.SetDestination(DynaHunter.DynaCampCoords[this._currentCamp]);
                        this._lastPosition = DynelManager.LocalPlayer.Position;
                        this._stuckTimer = 0f;
                        this._lastEtaCheckTime = 0f;
                        this._lastEtaPosition = DynelManager.LocalPlayer.Position;
                        this._etaSeconds = -1f;
                        this._lastEtaAnnounce = 0f;
                    }
                }
                return;
            }
            else
            {
                if (this._isTraveling)
                {
                    this._stuckTimer += deltaTime;
                    if (this._stuckTimer >= this._stuckCheckInterval)
                    {
                        Vector3 position = DynelManager.LocalPlayer.Position;
                        float num7 = Vector3.Distance(position, this._lastPosition);
                        if (num7 < this._stuckThreshold)
                        {
                            Chat.WriteLine("I am stuck! Reversing 3s, then right for 5s to recover...", ChatColor.Gold);
                            this._unstuckPhase = DynaHunter.UnstuckPhase.Backwards;
                            this._unstuckTimer = 0f;
                            return;
                        }
                        this._lastPosition = position;
                        this._stuckTimer = 0f;
                    }
                    if (this.AtCamp())
                    {
                        this._isTraveling = false;
                        this._waitingAtCamp = true;
                        this._campTimer = 0f;
                        this._dynaCheckTimer = 0f;
                        this._campVisitTimes[this._currentCamp] = DateTime.UtcNow;
                        this._etaSeconds = -1f;
                        this._lastEtaAnnounce = 0f;
                        Chat.WriteLine(string.Format("Arrived at camp {0}/{1}. Scanning for Dyna Boss...", this._currentCamp + 1, DynaHunter.DynaCampCoords.Count), ChatColor.Gold);
                    }
                }
                else if (this._waitingAtCamp)
                {
                    this._campTimer += deltaTime;
                    this._dynaCheckTimer += deltaTime;
                    if (this._waitingForDynaDeath)
                    {
                        if (this._currentTargetDyna == null || this._currentTargetDyna.Health <= 0)
                        {
                            if (this._currentTargetDyna != null)
                            {
                                this._lastKilledDynaName = this._currentTargetDyna.Name;
                                this._lastBagItemNames = this.GetInventoryItemNames();
                            }
                            this._waitingForDynaDeath = false;
                            this._lootWaiting = true;
                            this._lootWaitTimer = 8f;
                        }
                    }
                    else if (this._lootWaiting)
                    {
                        this._lootWaitTimer -= deltaTime;
                        if (this._lootWaitTimer <= 0f)
                        {
                            List<string> inventoryItemNames = this.GetInventoryItemNames();
                            List<string> newLoot = inventoryItemNames.Except(this._lastBagItemNames).ToList();
                            // LOG ALL LOOTED ITEMS HERE:
                            LogLoot(newLoot);

                            if (!string.IsNullOrEmpty(this._lastKilledDynaName))
                            {
                                this._dynaDropLog.Add(new DynaHunter.DynaDropLogEntry
                                {
                                    DynaName = this._lastKilledDynaName,
                                    DropNames = new List<string>(newLoot),
                                    TimeKilled = DateTime.Now
                                });
                                string str = (newLoot.Count > 0) ? string.Join(", ", newLoot) : "(no drops detected)";
                                Chat.WriteLine("Logged dyna kill: " + this._lastKilledDynaName + " => " + str, ChatColor.Gold);
                            }
                            this._lootWaiting = false;
                            this._lastKilledDynaName = "";
                            this._lastBagItemNames.Clear();
                            Chat.WriteLine("Looting wait complete. Running to least recently visited camp.", ChatColor.Gold);
                            this.MoveToLeastRecentlyVisitedCamp();
                        }
                    }
                    else
                    {
                        if (this._dynaCheckTimer >= this._dynaCheckInterval)
                        {
                            this._dynaCheckTimer = 0f;
                            if (this.TryFindAndAttackBestUniqueDyna())
                            {
                                Chat.WriteLine("Unique Dyna Boss found! Engaging...", ChatColor.Gold);
                                this._waitingForDynaDeath = true;
                                this._waitingAtCamp = true;
                                return;
                            }
                            Chat.WriteLine("No unique Dyna Boss found (all with same name or HP). Skipping to least recently visited camp...", ChatColor.Gold);
                            this._waitingAtCamp = false;
                            this.MoveToLeastRecentlyVisitedCamp();
                        }
                        if (this._campTimer >= this._campTimeout)
                        {
                            Chat.WriteLine("No Dyna Boss at this camp. Running to least recently visited camp...", ChatColor.Gold);
                            this._waitingAtCamp = false;
                            this.MoveToLeastRecentlyVisitedCamp();
                        }
                    }
                }
            }
        }

        private void MoveToLeastRecentlyVisitedCamp()
        {
            int currentCamp = -1;
            DateTime t = DateTime.MaxValue;
            List<int> list = (from i in Enumerable.Range(0, DynaHunter.DynaCampCoords.Count)
                              where !this._campVisitTimes.ContainsKey(i)
                              select i).ToList<int>();
            if (list.Count > 0)
            {
                Vector3 position = DynelManager.LocalPlayer.Position;
                float num = float.MaxValue;
                foreach (int num2 in list)
                {
                    float num3 = Vector3.Distance(position, DynaHunter.DynaCampCoords[num2]);
                    if (num3 < num)
                    {
                        num = num3;
                        currentCamp = num2;
                    }
                }
            }
            else
            {
                foreach (KeyValuePair<int, DateTime> keyValuePair in this._campVisitTimes)
                {
                    if (keyValuePair.Value < t)
                    {
                        t = keyValuePair.Value;
                        currentCamp = keyValuePair.Key;
                    }
                }
            }
            this._currentCamp = currentCamp;
            if (this._currentCamp == -1)
            {
                Chat.WriteLine("Error: No valid camp to move to!", ChatColor.Gold);
            }
            else
            {
                this._lastEtaCheckTime = 0f;
                this._lastEtaPosition = DynelManager.LocalPlayer.Position;
                this._etaSeconds = -1f;
                this._lastEtaAnnounce = 999f;
                Chat.WriteLine(string.Format("Running to camp {0}/{1}: {2} (least recently visited)", this._currentCamp + 1, DynaHunter.DynaCampCoords.Count, DynaHunter.DynaCampCoords[this._currentCamp]), ChatColor.Gold);
                MovementController.Instance.SetDestination(DynaHunter.DynaCampCoords[this._currentCamp]);
                this._isTraveling = true;
                this._lastPosition = DynelManager.LocalPlayer.Position;
                this._stuckTimer = 0f;
            }
        }

        private bool AtCamp()
        {
            Vector3 position = DynelManager.LocalPlayer.Position;
            return Vector3.Distance(position, DynaHunter.DynaCampCoords[this._currentCamp]) < this._campRadius;
        }

        private bool TryFindAndAttackBestUniqueDyna()
        {
            List<SimpleChar> list = (from d in DynelManager.NPCs
                                     where this.IsDynaBoss(d) && Vector3.Distance(d.Position, DynaHunter.DynaCampCoords[this._currentCamp]) < this._campRadius
                                     select d).ToList<SimpleChar>();
            if (list.Count == 0)
            {
                this._currentTargetDyna = null;
                return false;
            }
            else
            {
                List<IGrouping<string, SimpleChar>> source = (from d in list
                                                              group d by d.Name).ToList<IGrouping<string, SimpleChar>>();
                List<IGrouping<int, SimpleChar>> source2 = (from d in list
                                                            group d by d.Health).ToList<IGrouping<int, SimpleChar>>();
                IGrouping<string, SimpleChar> grouping = source.FirstOrDefault((IGrouping<string, SimpleChar> g) => g.Count<SimpleChar>() == 1);
                IGrouping<int, SimpleChar> grouping2 = source2.FirstOrDefault((IGrouping<int, SimpleChar> g) => g.Count<SimpleChar>() == 1);
                if (grouping != null)
                {
                    SimpleChar simpleChar = grouping.First<SimpleChar>();
                    simpleChar.Target();
                    DynelManager.LocalPlayer.Attack(simpleChar.Identity);
                    this._currentTargetDyna = simpleChar;
                    return true;
                }
                else if (grouping2 != null)
                {
                    SimpleChar simpleChar2 = grouping2.First<SimpleChar>();
                    simpleChar2.Target();
                    DynelManager.LocalPlayer.Attack(simpleChar2.Identity);
                    this._currentTargetDyna = simpleChar2;
                    return true;
                }
                else
                {
                    this._currentTargetDyna = null;
                    return false;
                }
            }
        }

        private bool IsDynaBoss(SimpleChar dynel)
        {
            if (!dynel.IsNpc || dynel.Health <= 0 || dynel.IsPet)
                return false;

            string text = dynel.Name.ToLower();
            if (text.Contains("boss") || text.Contains("dyna"))
                return true;

            return dynel.Level >= 60;
        }

        private void DelayAction(float seconds, Action action)
        {
            this._delayTimer = seconds;
            this._delayedAction = action;
        }

        private Vector3 RotateVector(Vector3 v, float yaw)
        {
            float num = (float)Math.Cos((double)yaw);
            float num2 = (float)Math.Sin((double)yaw);
            return new Vector3(v.X * num - v.Z * num2, v.Y, v.X * num2 + v.Z * num);
        }

        private class DynaDropLogEntry
        {
            public string DynaName;
            public List<string> DropNames;
            public DateTime TimeKilled;
        }

        private enum UnstuckPhase
        {
            None,
            Backwards,
            Right
        }
    }
}