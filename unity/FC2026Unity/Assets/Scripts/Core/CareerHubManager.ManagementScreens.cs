using System;
using System.Collections.Generic;
using System.Linq;
using FC2026.World;
using UnityEngine;

namespace FC2026.Core
{
    public sealed partial class CareerHubManager
    {
        private bool showSaveSlots;
        private bool showTrainingCenter;
        private bool showScoutingNetwork;
        private bool showCalendarInbox;
        private bool showNegotiationModal;
        private bool showAdminMatchSim;

        private int targetCareerSlot = 1;
        private Vector2 slotsScroll;

        private readonly HashSet<string> trainingSelectedPlayerIds = new(StringComparer.Ordinal);
        private Vector2 trainingScroll;

        private int scoutingTab; // 0 = Dispatch, 1 = Reports, 2 = Shortlist
        private int scoutDurationWeeks = 2;
        private string scoutNetConfed = "UEFA";
        private string scoutNetCountryId = string.Empty;
        private string scoutNetClubId = string.Empty;
        private Vector2 scoutNetScroll;

        private TransferNegotiationData activeNegotiation;
        private int negOfferFee;
        private int negOfferWage;
        private int negContractYears = 3;
        private int negAppBonus;
        private int negGoalBonus;
        private int negReleaseClause;
        private bool returnToScoutingAfterNegotiation;

        private Vector2 calendarScroll;

        private CareerAdminMatchSession adminMatchSession;
        private string adminSubOutId = string.Empty;
        private string adminSubInId = string.Empty;
        private Vector2 adminFeedScroll;
        private Vector2 adminPlayersScroll;

        private void Update()
        {
            if (showAdminMatchSim && adminMatchSession != null)
                adminMatchSession.Update(Time.deltaTime);
        }

        private void CloseManagementOverlays()
        {
            showSaveSlots = false;
            showTrainingCenter = false;
            showScoutingNetwork = false;
            showCalendarInbox = false;
            showNegotiationModal = false;
            showAdminMatchSim = false;
        }

        private void StartAdminMatchSim()
        {
            var session = CareerAdminMatchSession.Create(save);
            if (session == null)
            {
                notice = "No scheduled fixture available to simulate.";
                return;
            }

            adminMatchSession = session;
            adminSubOutId = string.Empty;
            adminSubInId = string.Empty;
            adminFeedScroll = Vector2.zero;
            adminPlayersScroll = Vector2.zero;
            showMatchPreview = false;
            showAdminMatchSim = true;
        }

        private void OpenNegotiationForPlayer(string playerId, bool fromScouting = false)
        {
            TransferNegotiationData neg;
            string msg;
            var ok = TransferNegotiationSystem.StartTransferNegotiation(save, playerId, out neg, out msg);
            notice = msg;
            if (!ok || neg == null)
                return;

            activeNegotiation = neg;
            negOfferFee = neg.offeredFee;
            negOfferWage = neg.offeredWage;
            negContractYears = neg.contractYears;
            negAppBonus = neg.appearanceBonus;
            negGoalBonus = neg.goalBonus;
            negReleaseClause = neg.releaseClause;
            returnToScoutingAfterNegotiation = fromScouting;
            showTransfers = false;
            showScoutingNetwork = false;
            showNegotiationModal = true;
        }

        private void DrawSaveSlots(Rect panel)
        {
            var x = panel.x + 18f;
            var width = panel.width - 36f;
            var headerY = DrawHeader(panel, "CAREER SAVE SLOTS",
                $"Active Slot: {CareerSaveSystem.ActiveSlot}  •  Stored on Device", true,
                () => showSaveSlots = false);

            var footerHeight = Mathf.Clamp(panel.height * 0.085f, 40f, 54f);
            var footerY = panel.yMax - footerHeight - 12f;
            var viewHeight = Mathf.Max(60f, footerY - headerY - 30f);

            var slots = CareerSaveSystem.ListSlots();
            var rowHeight = Mathf.Clamp(viewHeight / 5.2f, 58f, 92f);
            var gap = 8f;

            slotsScroll = GUI.BeginScrollView(new Rect(x, headerY, width, viewHeight), slotsScroll,
                new Rect(0f, 0f, width - 20f, slots.Length * (rowHeight + gap)));

            for (var i = 0; i < slots.Length; i++)
            {
                var summary = slots[i];
                var isActive = summary.slot == CareerSaveSystem.ActiveSlot;
                var rowRect = new Rect(0f, i * (rowHeight + gap), width - 20f, rowHeight);
                GUI.Box(rowRect, GUIContent.none, isActive ? heroCardStyle : cardStyle);

                var pad = 12f;
                var titleText = summary.hasSave
                    ? $"SLOT {summary.slot}: {summary.clubName}"
                    : $"SLOT {summary.slot}: EMPTY";
                var detailText = summary.hasSave
                    ? $"{summary.leagueName}  •  S{summary.season} W{summary.matchweek}  •  Budget {CareerTransferSystem.FormatMoney(summary.transferBudget)}  •  {summary.lastSavedUtc}"
                    : "Start a new Football Manager Life career in this slot.";

                var infoWidth = rowRect.width * 0.56f;
                GUI.Label(new Rect(rowRect.x + pad, rowRect.y + 8f, infoWidth, 24f), titleText, tileLabelStyle);
                GUI.Label(new Rect(rowRect.x + pad, rowRect.y + 32f, infoWidth, rowRect.height - 38f), detailText, cardCaptionStyle);

                var btnAreaX = rowRect.x + infoWidth + 10f;
                var btnAreaW = rowRect.xMax - pad - btnAreaX;
                var btnGap = 6f;
                var btnW = (btnAreaW - btnGap * 2f) / 3f;
                var btnH = Mathf.Min(36f, rowRect.height - 18f);
                var btnY = rowRect.y + (rowRect.height - btnH) * 0.5f;

                if (summary.hasSave)
                {
                    if (GUI.Button(new Rect(btnAreaX, btnY, btnW, btnH), isActive ? "ACTIVE" : "LOAD",
                        isActive ? accentButtonStyle : primaryButtonStyle))
                    {
                        var loaded = CareerSaveSystem.LoadSlot(summary.slot);
                        if (loaded != null)
                        {
                            save = loaded;
                            targetCareerSlot = summary.slot;
                            marketCache = null;
                            scoutCache = null;
                            showSaveSlots = false;
                            showHomeScreen = false;
                            notice = $"Loaded Slot {summary.slot}: {summary.clubName}.";
                        }
                    }

                    if (GUI.Button(new Rect(btnAreaX + btnW + btnGap, btnY, btnW, btnH), "NEW", buttonStyle))
                    {
                        targetCareerSlot = summary.slot;
                        browserCountryId = string.Empty;
                        showSaveSlots = false;
                        showHomeScreen = false;
                        showClubBrowser = true;
                    }

                    if (GUI.Button(new Rect(btnAreaX + (btnW + btnGap) * 2f, btnY, btnW, btnH), "DEL", dangerButtonStyle))
                    {
                        CareerSaveSystem.DeleteSlot(summary.slot);
                        if (save != null && save.saveSlot == summary.slot)
                            save = null;
                        notice = $"Deleted Slot {summary.slot}.";
                    }
                }
                else
                {
                    if (GUI.Button(new Rect(btnAreaX, btnY, btnAreaW, btnH), "START NEW IN SLOT", primaryButtonStyle))
                    {
                        targetCareerSlot = summary.slot;
                        browserCountryId = string.Empty;
                        showSaveSlots = false;
                        showHomeScreen = false;
                        showClubBrowser = true;
                    }
                }
            }

            GUI.EndScrollView();

            GUI.Label(new Rect(x, footerY - 24f, width, 20f), notice, noticeStyle);
            if (GUI.Button(new Rect(x, footerY, width, footerHeight), "BACK", buttonStyle))
                showSaveSlots = false;
        }

        private void DrawTrainingCenter(Rect panel)
        {
            TrainingCenterSystem.Normalize(save);
            var x = panel.x + 18f;
            var width = panel.width - 36f;
            var canTrain = TrainingCenterSystem.CanTrainThisWeek(save);
            var y = DrawHeader(panel, "TRAINING CENTER",
                $"Week {save.matchweek}  •  {(canTrain ? "Session Ready" : "Completed This Week")}", true,
                () => showTrainingCenter = false);

            var gap = 6f;
            var labelW = 92f;
            var rowH = 32f;

            // Focus selector (7 types across 2 compact rows or 1 row if wide).
            GUI.Label(new Rect(x, y, labelW, rowH), "FOCUS", cardTitleStyle);
            var focuses = TrainingCenterSystem.FocusTypes;
            var focusAreaW = width - labelW;
            var focusBtnW = (focusAreaW - gap * 3f) / 4f;
            for (var i = 0; i < focuses.Length; i++)
            {
                var row = i / 4;
                var col = i % 4;
                var rect = new Rect(x + labelW + col * (focusBtnW + gap), y + row * (rowH + 4f), focusBtnW, rowH);
                if (GUI.Button(rect, focuses[i].ToUpperInvariant(),
                    HubTheme.Tab(HubTheme.ResponsiveFontSize(64f, 9, 13), save.trainingPlan.focus == focuses[i])))
                {
                    TrainingCenterSystem.SetPlan(save, focuses[i], save.trainingPlan.intensity, save.trainingPlan.autoSelectFit);
                    CareerSaveSystem.Save(save);
                }
            }
            y += (rowH + 4f) * 2f + 4f;

            // Intensity selector (3 levels) + Participant Mode toggle.
            GUI.Label(new Rect(x, y, labelW, rowH), "INTENSITY", cardTitleStyle);
            var intensities = TrainingCenterSystem.Intensities;
            var intBtnW = (focusAreaW * 0.56f - gap * 2f) / 3f;
            for (var i = 0; i < intensities.Length; i++)
            {
                var rect = new Rect(x + labelW + i * (intBtnW + gap), y, intBtnW, rowH);
                if (GUI.Button(rect, intensities[i].ToUpperInvariant(),
                    HubTheme.Tab(HubTheme.ResponsiveFontSize(64f, 9, 13), save.trainingPlan.intensity == intensities[i])))
                {
                    TrainingCenterSystem.SetPlan(save, save.trainingPlan.focus, intensities[i], save.trainingPlan.autoSelectFit);
                    CareerSaveSystem.Save(save);
                }
            }

            var modeRect = new Rect(x + labelW + focusAreaW * 0.58f, y, focusAreaW * 0.42f, rowH);
            if (GUI.Button(modeRect, save.trainingPlan.autoSelectFit ? "PLAYERS: ALL FIT" : "PLAYERS: SELECTED", buttonStyle))
            {
                TrainingCenterSystem.SetPlan(save, save.trainingPlan.focus, save.trainingPlan.intensity,
                    !save.trainingPlan.autoSelectFit, trainingSelectedPlayerIds.ToArray());
                CareerSaveSystem.Save(save);
            }
            y += rowH + 8f;

            var footerH = Mathf.Clamp(panel.height * 0.08f, 38f, 48f);
            var footerY = panel.yMax - footerH - 12f;
            var viewH = Mathf.Max(80f, footerY - y - 34f);

            var squad = CareerTransferSystem.GetSquad(save, save.managedClubId);
            var itemH = 34f;
            trainingScroll = GUI.BeginScrollView(new Rect(x, y, width, viewH), trainingScroll,
                new Rect(0f, 0f, width - 20f, squad.Length * (itemH + 4f)));

            for (var i = 0; i < squad.Length; i++)
            {
                var p = squad[i];
                var st = PlayerProgressionSystem.TryGetState(save, p.Id);
                var injured = st != null && st.injuryWeeksRemaining > 0;
                var picked = save.trainingPlan.autoSelectFit
                    ? (!injured || save.trainingPlan.focus == "Recovery")
                    : trainingSelectedPlayerIds.Contains(p.Id);

                var row = new Rect(0f, i * (itemH + 4f), width - 20f, itemH);
                GUI.Box(row, GUIContent.none, picked ? heroCardStyle : cardStyle);

                var status = injured ? $"INJ {st.injuryWeeksRemaining}w"
                    : st != null && st.fatigue >= 62 ? "TIRED"
                    : "FIT";
                var fitVal = st != null ? st.fitness : 92;
                var fatVal = st != null ? st.fatigue : 8;
                var lvlVal = st != null ? st.level : 1;
                var text = $"#{p.ShirtNumber:00} {p.Name} ({PositionLabel(p.Position)})  •  OVR {p.Overall}  •  LV {lvlVal}  •  FIT {fitVal}%  FAT {fatVal}%  •  {status}";

                GUI.Label(new Rect(row.x + 10f, row.y, row.width - 96f, row.height), text, smallStyle);
                if (!save.trainingPlan.autoSelectFit)
                {
                    if (GUI.Button(new Rect(row.xMax - 84f, row.y + 4f, 76f, row.height - 8f),
                        picked ? "INCLUDED" : "SKIP", picked ? accentButtonStyle : buttonStyle))
                    {
                        if (!trainingSelectedPlayerIds.Add(p.Id))
                            trainingSelectedPlayerIds.Remove(p.Id);
                        TrainingCenterSystem.SetPlan(save, save.trainingPlan.focus, save.trainingPlan.intensity,
                            false, trainingSelectedPlayerIds.ToArray());
                    }
                }
            }

            GUI.EndScrollView();

            var summaryText = string.IsNullOrEmpty(save.trainingPlan.lastSummary)
                ? notice
                : save.trainingPlan.lastSummary;
            GUI.Label(new Rect(x, footerY - 24f, width, 20f), summaryText, noticeStyle);

            var half = (width - 10f) * 0.5f;
            if (GUI.Button(new Rect(x, footerY, half, footerH), "BACK TO CAREER", buttonStyle))
                showTrainingCenter = false;
            if (GUI.Button(new Rect(x + half + 10f, footerY, half, footerH),
                canTrain ? "RUN TRAINING SESSION" : "SESSION COMPLETED",
                canTrain ? primaryButtonStyle : buttonStyle))
            {
                if (TrainingCenterSystem.RunSession(save, out var summary))
                    CareerSaveSystem.Save(save);
                notice = summary;
            }
        }

        private void DrawScoutingNetwork(Rect panel)
        {
            ScoutingNetworkSystem.Normalize(save);
            var x = panel.x + 18f;
            var width = panel.width - 36f;
            var y = DrawHeader(panel, "SCOUTING NETWORK",
                $"Network Lv {save.scoutNetworkLevel}  •  Active {ScoutingNetworkSystem.ActiveAssignmentCount(save)}/{ScoutingNetworkSystem.MaxActiveAssignments(save)}  •  Reports {save.scoutReports.Length}",
                true, () => showScoutingNetwork = false);

            var gap = 8f;
            var tabH = 34f;
            var tabW = (width - gap * 2f) / 3f;
            var tabFont = HubTheme.ResponsiveFontSize(60f, 10, 15);
            if (GUI.Button(new Rect(x, y, tabW, tabH), "DISPATCH SCOUT", HubTheme.Tab(tabFont, scoutingTab == 0)))
            {
                scoutingTab = 0;
                scoutNetScroll = Vector2.zero;
            }
            if (GUI.Button(new Rect(x + tabW + gap, y, tabW, tabH), $"REPORTS ({save.scoutReports.Length})", HubTheme.Tab(tabFont, scoutingTab == 1)))
            {
                scoutingTab = 1;
                scoutNetScroll = Vector2.zero;
            }
            if (GUI.Button(new Rect(x + (tabW + gap) * 2f, y, tabW, tabH), $"SHORTLIST ({save.shortlistedPlayerIds.Length})", HubTheme.Tab(tabFont, scoutingTab == 2)))
            {
                scoutingTab = 2;
                scoutNetScroll = Vector2.zero;
            }
            y += tabH + 10f;

            var footerH = Mathf.Clamp(panel.height * 0.08f, 38f, 48f);
            var footerY = panel.yMax - footerH - 12f;
            var viewH = Mathf.Max(80f, footerY - y - 28f);

            if (scoutingTab == 0)
                DrawScoutingDispatch(x, y, width, viewH);
            else if (scoutingTab == 1)
                DrawScoutingReports(x, y, width, viewH);
            else
                DrawScoutingShortlist(x, y, width, viewH);

            GUI.Label(new Rect(x, footerY - 24f, width, 20f), notice, noticeStyle);
            if (GUI.Button(new Rect(x, footerY, width, footerH), "BACK TO CAREER", buttonStyle))
                showScoutingNetwork = false;
        }

        private void DrawScoutingDispatch(float x, float y, float width, float height)
        {
            // Duration row.
            var gap = 6f;
            GUI.Label(new Rect(x, y, 120f, 30f), "DURATION", cardTitleStyle);
            for (var w = 1; w <= 4; w++)
            {
                var btnW = 74f;
                if (GUI.Button(new Rect(x + 124f + (w - 1) * (btnW + gap), y, btnW, 30f), $"{w} WK",
                    HubTheme.Tab(HubTheme.ResponsiveFontSize(64f, 9, 13), scoutDurationWeeks == w)))
                {
                    scoutDurationWeeks = w;
                }
            }
            y += 36f;

            var country = WorldDatabase.GetCountry(scoutNetCountryId);
            if (country == null)
            {
                // Confederation tabs + country buttons.
                var cTabW = (width - gap * (Confederations.Length - 1)) / Confederations.Length;
                for (var i = 0; i < Confederations.Length; i++)
                {
                    var c = Confederations[i];
                    if (GUI.Button(new Rect(x + i * (cTabW + gap), y, cTabW, 30f), c,
                        HubTheme.Tab(HubTheme.ResponsiveFontSize(64f, 9, 13), scoutNetConfed == c)))
                    {
                        scoutNetConfed = c;
                        scoutNetScroll = Vector2.zero;
                    }
                }
                y += 36f;

                var countries = WorldDatabase.GetCountries().Where(c => c.Confederation == scoutNetConfed).ToArray();
                var cols = 4;
                var btnW = (width - gap * (cols - 1)) / cols;
                var btnH = 34f;
                var viewH = Mathf.Max(40f, height - 72f);
                var rows = Mathf.CeilToInt(countries.Length / (float)cols);
                scoutNetScroll = GUI.BeginScrollView(new Rect(x, y, width, viewH), scoutNetScroll,
                    new Rect(0f, 0f, width - 20f, rows * (btnH + gap)));
                for (var i = 0; i < countries.Length; i++)
                {
                    var r = new Rect((i % cols) * (btnW + gap), (i / cols) * (btnH + gap), btnW, btnH);
                    if (GUI.Button(r, countries[i].Name, buttonStyle))
                    {
                        scoutNetCountryId = countries[i].Id;
                        scoutNetClubId = string.Empty;
                        scoutNetScroll = Vector2.zero;
                    }
                }
                GUI.EndScrollView();
                return;
            }

            var cost = ScoutingNetworkSystem.CalculateMissionCost(country.Id, scoutDurationWeeks);
            var bar = new Rect(x, y, width, 36f);
            GUI.Label(new Rect(x, y, width - 270f, 36f),
                $"Target: {country.Name}  •  Cost: {CareerTransferSystem.FormatMoney(cost)}", tileLabelStyle);
            if (GUI.Button(new Rect(x + width - 264f, y, 160f, 34f), "SCOUT COUNTRY", primaryButtonStyle))
            {
                if (ScoutingNetworkSystem.StartAssignment(save, country.Id, string.Empty, scoutDurationWeeks, out var msg))
                {
                    CareerSaveSystem.Save(save);
                    scoutingTab = 1;
                }
                notice = msg;
            }
            if (GUI.Button(new Rect(x + width - 98f, y, 98f, 34f), "COUNTRIES", buttonStyle))
            {
                scoutNetCountryId = string.Empty;
                scoutNetClubId = string.Empty;
            }
            y += 42f;

            var league = WorldDatabase.GetLeagueForCountry(country.Id);
            var clubs = league == null ? Array.Empty<WorldClub>() : WorldDatabase.GetLeagueClubs(league.Id);
            var listH = Mathf.Max(40f, height - 78f);
            var rowH = 38f;
            scoutNetScroll = GUI.BeginScrollView(new Rect(x, y, width, listH), scoutNetScroll,
                new Rect(0f, 0f, width - 20f, clubs.Length * (rowH + 4f)));
            for (var i = 0; i < clubs.Length; i++)
            {
                var club = clubs[i];
                var rect = new Rect(0f, i * (rowH + 4f), width - 20f, rowH);
                GUI.Box(rect, GUIContent.none, cardStyle);
                GUI.Label(new Rect(rect.x + 12f, rect.y, rect.width - 170f, rect.height),
                    $"{club.Name}  •  STR {club.Strength}  •  {club.City}", smallStyle);
                if (GUI.Button(new Rect(rect.xMax - 150f, rect.y + 4f, 140f, rect.height - 8f),
                    "SCOUT CLUB", accentButtonStyle))
                {
                    if (ScoutingNetworkSystem.StartAssignment(save, country.Id, club.Id, scoutDurationWeeks, out var msg))
                    {
                        CareerSaveSystem.Save(save);
                        scoutingTab = 1;
                    }
                    notice = msg;
                }
            }
            GUI.EndScrollView();
        }

        private void DrawScoutingReports(float x, float y, float width, float height)
        {
            var active = save.scoutAssignments.Where(a => a != null && !a.completed).ToArray();
            var reports = save.scoutReports ?? Array.Empty<ScoutReportData>();
            var rowH = 44f;
            var totalRows = Math.Max(1, active.Length + reports.Length);
            scoutNetScroll = GUI.BeginScrollView(new Rect(x, y, width, height), scoutNetScroll,
                new Rect(0f, 0f, width - 20f, totalRows * (rowH + 6f) + 20f));

            var curY = 0f;
            foreach (var a in active)
            {
                var cName = WorldDatabase.GetCountry(a.countryId)?.Name ?? a.countryId;
                var clubName = string.IsNullOrEmpty(a.clubId) ? "Regional Scan" : (WorldDatabase.GetClub(a.clubId)?.Name ?? a.clubId);
                var rect = new Rect(0f, curY, width - 20f, rowH);
                GUI.Box(rect, GUIContent.none, heroCardStyle);
                GUI.Label(new Rect(rect.x + 12f, rect.y, rect.width - 24f, rect.height),
                    $"ACTIVE MISSION: {cName} ({clubName})  •  {a.weeksRemaining} week(s) remaining", tileLabelStyle);
                curY += rowH + 6f;
            }

            foreach (var r in reports)
            {
                var p = WorldDatabase.GetPlayer(r.playerId);
                if (p == null)
                    continue;
                var club = WorldDatabase.GetClub(r.clubId);
                var rect = new Rect(0f, curY, width - 20f, rowH);
                GUI.Box(rect, GUIContent.none, cardStyle);
                var ovrRange = r.estimatedMinOverall == r.estimatedMaxOverall
                    ? r.estimatedMinOverall.ToString()
                    : $"{r.estimatedMinOverall}-{r.estimatedMaxOverall}";
                var text = $"{p.Name} ({PositionLabel(p.Position)}, {club?.ShortName ?? "?"})  •  OVR {ovrRange}  POT {r.estimatedPotentialMin}-{r.estimatedPotentialMax}  •  {r.confidence}% Conf  •  {r.recommendation}";
                GUI.Label(new Rect(rect.x + 10f, rect.y, rect.width - 210f, rect.height), text, smallStyle);

                var isShort = ScoutingNetworkSystem.IsShortlisted(save, p.Id);
                if (GUI.Button(new Rect(rect.xMax - 196f, rect.y + 6f, 92f, rect.height - 12f),
                    isShort ? "SAVED" : "SHORTLIST", isShort ? accentButtonStyle : buttonStyle))
                {
                    ScoutingNetworkSystem.ToggleShortlist(save, p.Id, out var added);
                    CareerSaveSystem.Save(save);
                    notice = added ? $"{p.Name} added to shortlist." : $"{p.Name} removed from shortlist.";
                }
                if (GUI.Button(new Rect(rect.xMax - 98f, rect.y + 6f, 90f, rect.height - 12f),
                    "NEGOTIATE", primaryButtonStyle))
                {
                    OpenNegotiationForPlayer(p.Id, true);
                }

                curY += rowH + 6f;
            }

            if (active.Length == 0 && reports.Length == 0)
            {
                var empty = new Rect(0f, 0f, width - 20f, 70f);
                GUI.Box(empty, GUIContent.none, cardStyle);
                GUI.Label(new Rect(14f, 10f, empty.width - 28f, 50f),
                    "No scouting missions or reports yet. Dispatch a scout to reveal hidden foreign ratings.", bodyStyle);
            }

            GUI.EndScrollView();
        }

        private void DrawScoutingShortlist(float x, float y, float width, float height)
        {
            var ids = save.shortlistedPlayerIds ?? Array.Empty<string>();
            var rowH = 44f;
            scoutNetScroll = GUI.BeginScrollView(new Rect(x, y, width, height), scoutNetScroll,
                new Rect(0f, 0f, width - 20f, Math.Max(1, ids.Length) * (rowH + 6f)));

            if (ids.Length == 0)
            {
                var empty = new Rect(0f, 0f, width - 20f, 70f);
                GUI.Box(empty, GUIContent.none, cardStyle);
                GUI.Label(new Rect(14f, 10f, empty.width - 28f, 50f),
                    "Your transfer shortlist is empty. Add targets from Market or Scouting Reports.", bodyStyle);
            }
            else
            {
                for (var i = 0; i < ids.Length; i++)
                {
                    var p = WorldDatabase.GetPlayer(ids[i]);
                    if (p == null)
                        continue;
                    var clubId = CareerTransferSystem.ClubOf(save, p.Id);
                    var clubName = string.IsNullOrEmpty(clubId) ? "Free Agent" : (WorldDatabase.GetClub(clubId)?.Name ?? clubId);
                    var rect = new Rect(0f, i * (rowH + 6f), width - 20f, rowH);
                    GUI.Box(rect, GUIContent.none, cardStyle);
                    var ovrDisp = ScoutingNetworkSystem.GetDisplayOverall(save, p);
                    var price = CareerTransferSystem.PriceFor(save, p.Id);
                    GUI.Label(new Rect(rect.x + 10f, rect.y, rect.width - 210f, rect.height),
                        $"{p.Name} ({PositionLabel(p.Position)})  •  {clubName}  •  OVR {ovrDisp}  •  Est {CareerTransferSystem.FormatMoney(price)}",
                        smallStyle);

                    if (GUI.Button(new Rect(rect.xMax - 196f, rect.y + 6f, 92f, rect.height - 12f), "REMOVE", dangerButtonStyle))
                    {
                        ScoutingNetworkSystem.ToggleShortlist(save, p.Id, out _);
                        CareerSaveSystem.Save(save);
                    }
                    if (GUI.Button(new Rect(rect.xMax - 98f, rect.y + 6f, 90f, rect.height - 12f), "NEGOTIATE", primaryButtonStyle))
                    {
                        OpenNegotiationForPlayer(p.Id, true);
                    }
                }
            }

            GUI.EndScrollView();
        }

        private void DrawNegotiationScreen(Rect panel)
        {
            if (activeNegotiation == null)
            {
                showNegotiationModal = false;
                return;
            }

            var player = WorldDatabase.GetPlayer(activeNegotiation.playerId);
            var club = WorldDatabase.GetClub(activeNegotiation.sellingClubId);
            var x = panel.x + 20f;
            var width = panel.width - 40f;
            var title = activeNegotiation.isRenewal ? "CONTRACT RENEWAL" : "TRANSFER NEGOTIATION";
            var y = DrawHeader(panel, title,
                $"{player?.Name ?? activeNegotiation.playerId}  •  {club?.Name ?? "Free Agent"}  •  Round {activeNegotiation.round}/{activeNegotiation.maxRounds} ({activeNegotiation.status})",
                true, () =>
                {
                    showNegotiationModal = false;
                    if (returnToScoutingAfterNegotiation) showScoutingNetwork = true;
                    else showTransfers = true;
                });

            var card = new Rect(x, y, width, 62f);
            GUI.Box(card, GUIContent.none, heroCardStyle);
            GUI.Label(new Rect(card.x + 14f, card.y + 8f, card.width - 28f, 46f),
                activeNegotiation.lastMessage, bodyStyle);
            y += 72f;

            var rowH = 38f;
            var gap = 8f;
            if (!activeNegotiation.isRenewal && activeNegotiation.askingFee > 0)
            {
                DrawStepAdjustRow(new Rect(x, y, width, rowH), "TRANSFER FEE",
                    CareerTransferSystem.FormatMoney(negOfferFee),
                    () => negOfferFee = Math.Max(0, negOfferFee - 50000),
                    () => negOfferFee += 50000);
                y += rowH + gap;
            }

            DrawStepAdjustRow(new Rect(x, y, width, rowH), "WEEKLY WAGE",
                CareerTransferSystem.FormatMoney(negOfferWage) + "/wk",
                () => negOfferWage = Math.Max(500, negOfferWage - 200),
                () => negOfferWage += 200);
            y += rowH + gap;

            DrawStepAdjustRow(new Rect(x, y, width, rowH), "CONTRACT YEARS",
                negContractYears + (negContractYears == 1 ? " Year" : " Years"),
                () => negContractYears = Math.Max(1, negContractYears - 1),
                () => negContractYears = Math.Min(5, negContractYears + 1));
            y += rowH + gap;

            DrawStepAdjustRow(new Rect(x, y, width, rowH), "APPEARANCE BONUS",
                CareerTransferSystem.FormatMoney(negAppBonus),
                () => negAppBonus = Math.Max(0, negAppBonus - 100),
                () => negAppBonus += 100);
            y += rowH + gap;

            DrawStepAdjustRow(new Rect(x, y, width, rowH), "GOAL BONUS",
                CareerTransferSystem.FormatMoney(negGoalBonus),
                () => negGoalBonus = Math.Max(0, negGoalBonus - 100),
                () => negGoalBonus += 100);
            y += rowH + gap;

            DrawStepAdjustRow(new Rect(x, y, width, rowH), "RELEASE CLAUSE",
                CareerTransferSystem.FormatMoney(negReleaseClause),
                () => negReleaseClause = Math.Max(0, negReleaseClause - 100000),
                () => negReleaseClause += 100000);

            var footerH = Mathf.Clamp(panel.height * 0.085f, 40f, 52f);
            var footerY = panel.yMax - footerH - 12f;
            var half = (width - 10f) * 0.5f;

            if (GUI.Button(new Rect(x, footerY, half, footerH),
                activeNegotiation.status == "Active" ? "WALK AWAY" : "CLOSE", buttonStyle))
            {
                if (activeNegotiation.status == "Active")
                    TransferNegotiationSystem.CancelNegotiation(save, activeNegotiation.negotiationId);
                CareerSaveSystem.Save(save);
                showNegotiationModal = false;
                if (returnToScoutingAfterNegotiation) showScoutingNetwork = true;
                else showTransfers = true;
            }

            if (activeNegotiation.status == "Active")
            {
                if (GUI.Button(new Rect(x + half + 10f, footerY, half, footerH), "SUBMIT OFFER", primaryButtonStyle))
                {
                    var agreed = TransferNegotiationSystem.SubmitOffer(
                        save,
                        activeNegotiation.negotiationId,
                        negOfferFee,
                        negOfferWage,
                        negContractYears,
                        negAppBonus,
                        negGoalBonus,
                        negReleaseClause,
                        out var msg);
                    CareerSaveSystem.Save(save);
                    notice = msg;
                    if (agreed)
                    {
                        marketCache = null;
                        scoutCache = null;
                    }
                }
            }
            else
            {
                if (GUI.Button(new Rect(x + half + 10f, footerY, half, footerH), "DONE", primaryButtonStyle))
                {
                    showNegotiationModal = false;
                    marketCache = null;
                    if (returnToScoutingAfterNegotiation) showScoutingNetwork = true;
                    else showTransfers = true;
                }
            }
        }

        private void DrawStepAdjustRow(Rect rect, string label, string valueText, Action onMinus, Action onPlus)
        {
            GUI.Box(rect, GUIContent.none, cardStyle);
            GUI.Label(new Rect(rect.x + 12f, rect.y, rect.width * 0.36f, rect.height), label, cardTitleStyle);
            GUI.Label(new Rect(rect.x + rect.width * 0.38f, rect.y, rect.width * 0.32f, rect.height), valueText, statValueStyle);
            if (GUI.Button(new Rect(rect.xMax - 126f, rect.y + 4f, 56f, rect.height - 8f), "-", buttonStyle))
                onMinus();
            if (GUI.Button(new Rect(rect.xMax - 64f, rect.y + 4f, 56f, rect.height - 8f), "+", accentButtonStyle))
                onPlus();
        }

        private void DrawAdminMatchSim(Rect panel)
        {
            if (adminMatchSession == null)
            {
                showAdminMatchSim = false;
                return;
            }

            var x = panel.x + 18f;
            var width = panel.width - 36f;
            var y = DrawHeader(panel, "ADMINISTRATIVE MATCH SIM",
                $"{adminMatchSession.CompetitionName}  •  {(adminMatchSession.UserIsHome ? "HOME" : "AWAY")}  •  {adminMatchSession.CurrentMinute:00}' / 90'",
                false, null);

            // Scoreboard card.
            var scoreH = 74f;
            var scoreRect = new Rect(x, y, width, scoreH);
            GUI.Box(scoreRect, GUIContent.none, heroCardStyle);
            GUI.Label(new Rect(scoreRect.x + 14f, scoreRect.y + 10f, scoreRect.width * 0.38f, 30f),
                adminMatchSession.UserClubName, tileLabelStyle);
            GUI.Label(new Rect(scoreRect.x + scoreRect.width * 0.38f, scoreRect.y + 6f, scoreRect.width * 0.24f, 40f),
                $"{adminMatchSession.UserGoals}  —  {adminMatchSession.OpponentGoals}", matchVsStyle);
            GUI.Label(new Rect(scoreRect.x + scoreRect.width * 0.62f, scoreRect.y + 10f, scoreRect.width * 0.38f - 14f, 30f),
                adminMatchSession.OpponentClubName, statValueStyle);

            var statsLine = $"POSS {adminMatchSession.UserPossessionPercent}% - {100 - adminMatchSession.UserPossessionPercent}%   •   " +
                            $"SHOTS {adminMatchSession.UserShots} ({adminMatchSession.UserShotsOnTarget}) - {adminMatchSession.OpponentShots} ({adminMatchSession.OpponentShotsOnTarget})   •   " +
                            $"ATTACKS {adminMatchSession.UserDangerousAttacks} - {adminMatchSession.OpponentDangerousAttacks}";
            GUI.Label(new Rect(scoreRect.x + 14f, scoreRect.y + 44f, scoreRect.width - 28f, 22f), statsLine, noticeStyle);
            y += scoreH + 8f;

            // Speed & Tactical Controls.
            var ctrlH = 32f;
            var gap = 5f;
            if (!adminMatchSession.IsFinished)
            {
                var pauseW = 86f;
                if (GUI.Button(new Rect(x, y, pauseW, ctrlH), adminMatchSession.IsPaused ? "RESUME" : "PAUSE",
                    adminMatchSession.IsPaused ? primaryButtonStyle : buttonStyle))
                {
                    adminMatchSession.IsPaused = !adminMatchSession.IsPaused;
                }

                var speedX = x + pauseW + gap;
                var speedW = 54f;
                for (var i = 0; i < CareerAdminMatchSession.SpeedOptions.Length; i++)
                {
                    var spd = CareerAdminMatchSession.SpeedOptions[i];
                    var active = Math.Abs(adminMatchSession.SpeedMultiplier - spd) < 0.01f;
                    if (GUI.Button(new Rect(speedX + i * (speedW + gap), y, speedW, ctrlH), spd + "x",
                        HubTheme.Tab(HubTheme.ResponsiveFontSize(66f, 9, 13), active)))
                    {
                        adminMatchSession.SpeedMultiplier = spd;
                    }
                }

                var tacStartX = speedX + CareerAdminMatchSession.SpeedOptions.Length * (speedW + gap) + 8f;
                var tacStyles = CareerFormationSystem.TacticalStyles;
                var tacW = Mathf.Max(58f, (x + width - tacStartX - gap * (tacStyles.Length - 1) - 86f) / tacStyles.Length);
                for (var i = 0; i < tacStyles.Length; i++)
                {
                    var st = tacStyles[i];
                    if (GUI.Button(new Rect(tacStartX + i * (tacW + gap), y, tacW, ctrlH), st.ToUpperInvariant(),
                        HubTheme.Tab(HubTheme.ResponsiveFontSize(70f, 8, 12), adminMatchSession.UserTactic == st)))
                    {
                        adminMatchSession.SetUserTactics(adminMatchSession.UserFormation, st);
                    }
                }

                if (GUI.Button(new Rect(x + width - 80f, y, 80f, ctrlH), "SKIP FT", accentButtonStyle))
                    adminMatchSession.SkipToFullTime();
            }
            else
            {
                GUI.Label(new Rect(x, y, width, ctrlH),
                    "FULL TIME — Review player ratings and stats below, then save result to career.", highlightStyle);
            }
            y += ctrlH + 8f;

            var footerH = Mathf.Clamp(panel.height * 0.08f, 38f, 48f);
            var footerY = panel.yMax - footerH - 12f;
            var splitH = Mathf.Max(110f, footerY - y - 10f);
            var leftW = width * 0.48f;
            var rightX = x + leftW + 10f;
            var rightW = width - leftW - 10f;

            // Left: Live Match Events Feed.
            GUI.Box(new Rect(x, y, leftW, splitH), GUIContent.none, cardStyle);
            GUI.Label(new Rect(x + 10f, y + 6f, leftW - 20f, 20f), "LIVE COMMENTARY & EVENTS", cardTitleStyle);
            var events = adminMatchSession.Events;
            adminFeedScroll = GUI.BeginScrollView(new Rect(x + 6f, y + 28f, leftW - 12f, splitH - 34f),
                adminFeedScroll, new Rect(0f, 0f, leftW - 28f, events.Count * 24f));
            for (var i = 0; i < events.Count; i++)
            {
                var ev = events[i];
                var st = ev.Kind == "Goal" ? highlightStyle : smallStyle;
                GUI.Label(new Rect(4f, i * 24f, leftW - 34f, 22f), ev.Text, st);
            }
            GUI.EndScrollView();

            // Right: Pitch XI, Ratings & Substitutions.
            GUI.Box(new Rect(rightX, y, rightW, splitH), GUIContent.none, cardStyle);
            GUI.Label(new Rect(rightX + 10f, y + 6f, rightW - 20f, 20f),
                $"SQUAD RATINGS & SUBS ({adminMatchSession.SubstitutionsUsed}/{CareerAdminMatchSession.MaxSubstitutions})",
                cardTitleStyle);

            var players = adminMatchSession.UserPlayers;
            var pRowH = 26f;
            var subBarH = adminMatchSession.IsFinished ? 0f : 34f;
            adminPlayersScroll = GUI.BeginScrollView(new Rect(rightX + 6f, y + 28f, rightW - 12f, splitH - 36f - subBarH),
                adminPlayersScroll, new Rect(0f, 0f, rightW - 28f, players.Count * pRowH));

            for (var i = 0; i < players.Count; i++)
            {
                var mp = players[i];
                var row = new Rect(0f, i * pRowH, rightW - 28f, pRowH - 2f);
                var selected = mp.Player.Id == adminSubOutId || mp.Player.Id == adminSubInId;
                var stateTag = mp.SentOff ? "RED" : mp.Injured ? "INJ" : mp.OnPitch ? "XI" : mp.SubbedOut ? "OFF" : "SUB";
                var info = $"{stateTag} {ShortPlayerName(mp.Player.Name)} ({PositionLabel(mp.Player.Position)})  STA {Mathf.RoundToInt(mp.Stamina)}%  G{mp.Goals} A{mp.Assists}  RTG {mp.Rating:0.0}";
                if (GUI.Button(row, info, selected ? selectedRowStyle : rowStyle))
                {
                    if (mp.OnPitch && !mp.SentOff)
                        adminSubOutId = mp.Player.Id;
                    else if (!mp.OnPitch && !mp.SubbedOut && !mp.SentOff && !mp.Injured)
                        adminSubInId = mp.Player.Id;
                }
            }
            GUI.EndScrollView();

            if (!adminMatchSession.IsFinished)
            {
                var subBtnRect = new Rect(rightX + 8f, y + splitH - subBarH - 2f, rightW - 16f, subBarH - 4f);
                var canSub = !string.IsNullOrEmpty(adminSubOutId) && !string.IsNullOrEmpty(adminSubInId);
                if (GUI.Button(subBtnRect,
                    canSub ? "CONFIRM SUBSTITUTION" : "TAP XI PLAYER + SUB TO SWAP",
                    canSub ? primaryButtonStyle : buttonStyle) && canSub)
                {
                    if (adminMatchSession.MakeSubstitution(adminSubOutId, adminSubInId, out var msg))
                    {
                        adminSubOutId = string.Empty;
                        adminSubInId = string.Empty;
                    }
                    notice = msg;
                }
            }

            if (adminMatchSession.IsFinished)
            {
                if (GUI.Button(new Rect(x, footerY, width, footerH), "SAVE RESULT & RETURN TO CAREER", primaryButtonStyle))
                {
                    if (adminMatchSession.CommitToCareer(save))
                        CareerSaveSystem.Save(save);
                    showAdminMatchSim = false;
                    adminMatchSession = null;
                    notice = "Administrative match result recorded & player progression updated.";
                }
            }
            else
            {
                if (GUI.Button(new Rect(x, footerY, width, footerH), "ABANDON SIM & RETURN", dangerButtonStyle))
                {
                    showAdminMatchSim = false;
                    adminMatchSession = null;
                    notice = "Match simulation cancelled without saving result.";
                }
            }
        }

        private void DrawCalendarInbox(Rect panel)
        {
            SeasonCalendarSystem.Normalize(save);
            var x = panel.x + 18f;
            var width = panel.width - 36f;
            var y = DrawHeader(panel, "CALENDAR, FINANCES & INBOX",
                $"{SeasonCalendarSystem.GetDateLabel(save)}  •  {TransferWindowSystem.GetWindowStatusLabel(save)}",
                true, () => showCalendarInbox = false);

            var financeCard = new Rect(x, y, width, 62f);
            GUI.Box(financeCard, GUIContent.none, heroCardStyle);
            var wageBill = CareerTransferSystem.WageBill(save);
            var wageBudget = CareerTransferSystem.WageBudget(CareerLeagueSystem.GetManagedClub(save));
            GUI.Label(new Rect(financeCard.x + 12f, financeCard.y + 8f, financeCard.width - 24f, 24f),
                $"BUDGET: {CareerTransferSystem.FormatMoney(save.transferBudget)}   •   WEEKLY WAGES: {CareerTransferSystem.FormatMoney(wageBill)} / {CareerTransferSystem.FormatMoney(wageBudget)}",
                tileLabelStyle);
            GUI.Label(new Rect(financeCard.x + 12f, financeCard.y + 34f, financeCard.width - 24f, 22f),
                $"Total Wages Paid: {CareerTransferSystem.FormatMoney(save.totalWagesPaid)}   •   Matchday Revenue: {CareerTransferSystem.FormatMoney(save.totalMatchRevenue)}   •   {save.lastFinanceSummary}",
                cardCaptionStyle);
            y += 70f;

            var schedule = SeasonCalendarSystem.GetUpcomingSchedule(save);
            var inbox = save.calendar.inboxEvents ?? Array.Empty<ClubCalendarEventData>();
            var footerH = Mathf.Clamp(panel.height * 0.08f, 38f, 48f);
            var footerY = panel.yMax - footerH - 12f;
            var viewH = Mathf.Max(80f, footerY - y - 10f);

            var rowH = 44f;
            var total = schedule.Length + inbox.Length + 2;
            calendarScroll = GUI.BeginScrollView(new Rect(x, y, width, viewH), calendarScroll,
                new Rect(0f, 0f, width - 20f, total * (rowH + 6f)));

            var curY = 0f;
            GUI.Label(new Rect(4f, curY, width - 28f, 24f), "UPCOMING THIS WEEK", cardTitleStyle);
            curY += 28f;
            foreach (var ev in schedule)
            {
                var r = new Rect(0f, curY, width - 20f, rowH);
                GUI.Box(r, GUIContent.none, cardStyle);
                GUI.Label(new Rect(r.x + 10f, r.y + 4f, r.width - 20f, 20f), $"[{ev.category.ToUpperInvariant()}] {ev.title}", tileLabelStyle);
                GUI.Label(new Rect(r.x + 10f, r.y + 22f, r.width - 20f, 18f), ev.detail, cardCaptionStyle);
                curY += rowH + 6f;
            }

            curY += 6f;
            GUI.Label(new Rect(4f, curY, width - 28f, 24f), "CLUB INBOX LOG", cardTitleStyle);
            curY += 28f;
            foreach (var ev in inbox)
            {
                var r = new Rect(0f, curY, width - 20f, rowH);
                GUI.Box(r, GUIContent.none, cardStyle);
                GUI.Label(new Rect(r.x + 10f, r.y + 4f, r.width - 20f, 20f), $"S{ev.season} W{ev.matchweek} [{ev.category.ToUpperInvariant()}] {ev.title}", tileLabelStyle);
                GUI.Label(new Rect(r.x + 10f, r.y + 22f, r.width - 20f, 18f), ev.detail, cardCaptionStyle);
                curY += rowH + 6f;
            }

            GUI.EndScrollView();

            if (GUI.Button(new Rect(x, footerY, width, footerH), "BACK TO CAREER", buttonStyle))
                showCalendarInbox = false;
        }
    }
}
