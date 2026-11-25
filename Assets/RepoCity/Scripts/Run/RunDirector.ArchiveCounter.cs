using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace RepoCity.Run
{
    // The Archive at its kiosk's counter (the Nov 24 second batch, item 4), in place of its screen: five things on the
    // counter, one for each section. The Relay is a receiver whose screen lists the packets caught (each opens as a note);
    // Assessment 35-014 is a bound copy that opens as a book, turned page by page (the pages not found yet blank); the
    // Last commits are a stack of slips and the Shards a case of glowing shards (lists, each opening as a note; his own
    // memories he tells himself, in his comm box, as before); the Ledger is a book open at the run history. Folio, the
    // archivist, says the rest. Reading an entry marks it read.
    public partial class RunDirector
    {
        /// <summary>For tests: the Archive's things on the counter, the sheet or book open up close, and its list's pick.</summary>
        public IReadOnlyList<CounterItem> ArchiveItems => archiveItems;
        public KioskSheet ArchiveSheet => archiveSheet;
        public FlipBook ArchiveBookOpen => archiveBook;
        public int ArchivePick { get; private set; }

        List<CounterItem> archiveItems;
        KioskSheet archiveSheet;
        FlipBook archiveBook;

        // The counter's things, left to right as he sees them: in section order.
        void BuildArchiveCounter(Kiosk k)
        {
            archiveItems = new List<CounterItem>();
            var mat = game.glowMaterial;
            var edge = k.Edge;
            var body = new Color(0.05f, 0.09f, 0.18f);
            float[] across = { -0.96f, -0.48f, 0f, 0.48f, 0.96f };
            for (int s = 0; s < ArchiveBook.SectionKeys.Length; s++)
            {
                var kit = new MeshKit();
                Vector3 size;
                switch (s)
                {
                    case ArchiveBook.Relay: // a receiver: its body, a lit screen, a dial and an aerial
                        kit.Box(new Vector3(0f, 0.09f, 0f), new Vector3(0.34f, 0.18f, 0.16f), body);
                        kit.Box(new Vector3(-0.04f, 0.1f, -0.081f), new Vector3(0.2f, 0.1f, 0.01f), edge * 0.9f);
                        kit.Box(new Vector3(0.12f, 0.1f, -0.082f), new Vector3(0.05f, 0.05f, 0.012f), edge * 0.5f);
                        kit.Box(new Vector3(0.13f, 0.3f, 0.04f), new Vector3(0.012f, 0.26f, 0.012f), Quaternion.Euler(0f, 0f, -12f), edge * 0.7f);
                        size = new Vector3(0.34f, 0.3f, 0.16f);
                        break;
                    case ArchiveBook.Report: // a bound report, closed, its spine lit and a band across its cover
                        kit.Box(new Vector3(0f, 0.025f, 0f), new Vector3(0.24f, 0.05f, 0.32f), Quaternion.Euler(0f, 8f, 0f), new Color(0.12f, 0.16f, 0.3f));
                        kit.Box(new Vector3(-0.115f, 0.026f, 0f), new Vector3(0.02f, 0.054f, 0.32f), Quaternion.Euler(0f, 8f, 0f), edge * 0.8f);
                        kit.Box(new Vector3(0f, 0.052f, 0.02f), new Vector3(0.2f, 0.004f, 0.05f), Quaternion.Euler(0f, 8f, 0f), new Color(0.9f, 0.9f, 0.85f));
                        size = new Vector3(0.26f, 0.06f, 0.34f);
                        break;
                    case ArchiveBook.Ghosts: // a stack of commit slips
                        for (int i = 0; i < 5; i++)
                            kit.Box(new Vector3(0.01f * (i % 2), 0.006f + i * 0.008f, 0f), new Vector3(0.18f, 0.006f, 0.26f), Quaternion.Euler(0f, -10f + i * 6f, 0f),
                                    i == 4 ? new Color(0.92f, 0.94f, 0.96f) : new Color(0.7f, 0.75f, 0.82f));
                        kit.Box(new Vector3(0f, 0.046f, 0.03f), new Vector3(0.12f, 0.002f, 0.012f), Quaternion.Euler(0f, 14f, 0f), edge * 0.6f);
                        size = new Vector3(0.24f, 0.06f, 0.3f);
                        break;
                    case ArchiveBook.Shards: // a little case with three shards glowing in it
                        kit.Box(new Vector3(0f, 0.015f, 0f), new Vector3(0.26f, 0.03f, 0.18f), body);
                        kit.Box(new Vector3(-0.07f, 0.09f, 0f), new Vector3(0.03f, 0.13f, 0.03f), Quaternion.Euler(0f, 20f, 10f), edge * 1.3f);
                        kit.Box(new Vector3(0.0f, 0.11f, 0.02f), new Vector3(0.035f, 0.17f, 0.035f), Quaternion.Euler(0f, 45f, -6f), new Color(1.6f, 0.9f, 1.8f));
                        kit.Box(new Vector3(0.07f, 0.08f, -0.01f), new Vector3(0.028f, 0.11f, 0.028f), Quaternion.Euler(0f, 70f, -14f), edge * 1.1f);
                        size = new Vector3(0.26f, 0.2f, 0.18f);
                        break;
                    default: // the Ledger: a thick book with a ribbon
                        kit.Box(new Vector3(0f, 0.04f, 0f), new Vector3(0.26f, 0.08f, 0.34f), Quaternion.Euler(0f, -6f, 0f), new Color(0.2f, 0.14f, 0.1f));
                        kit.Box(new Vector3(0.02f, 0.041f, -0.17f), new Vector3(0.02f, 0.082f, 0.004f), Quaternion.Euler(0f, -6f, 0f), new Color(0.9f, 0.85f, 0.7f));
                        kit.Box(new Vector3(0.05f, 0.05f, 0.17f), new Vector3(0.012f, 0.002f, 0.09f), Quaternion.Euler(0f, -6f, 0f), edge);
                        size = new Vector3(0.28f, 0.09f, 0.36f);
                        break;
                }
                archiveItems.Add(CounterItem.Create(k, ArchiveBook.SectionKeys[s], StoryLines.Get($"archive.sec.{ArchiveBook.SectionKeys[s]}").ToUpperInvariant(),
                                                    across[s], kit, mat, size));
            }
            archiveSheet = KioskSheet.Create(k.transform, KioskSheet.Look.Paper, k.Ink);
            archiveBook = FlipBook.Create(k.transform, k.Edge);
            archiveBook.gameObject.SetActive(false);
            RefreshArchiveTags();
        }

        // Each thing's tag: its name, and how many new things it holds.
        void RefreshArchiveTags()
        {
            if (archiveItems == null) return;
            var d = Store.Data;
            for (int s = 0; s < archiveItems.Count; s++)
            {
                int unread = s < ArchiveBook.Ledger ? ArchiveBook.Unread(d, s) : 0;
                string name = StoryLines.Get($"archive.sec.{ArchiveBook.SectionKeys[s]}").ToUpperInvariant();
                archiveItems[s].SetTag(unread > 0 ? $"{name}\n{unread} new" : name);
            }
        }

        /// <summary>Folio's word on coming to the counter, by how far the story's got.</summary>
        string ArchiveGreeting()
        {
            var d = Store.Data;
            string stage = !string.IsNullOrEmpty(d.ending) ? "late" : d.missionsDone.Contains("m5") ? "mid" : "early";
            var ids = new List<string>();
            for (int i = 1; StoryLines.Has($"folio.greet.{stage}.{i}"); i++) ids.Add($"folio.greet.{stage}.{i}");
            return ids.Count > 0 ? ids[Random.Range(0, ids.Count)] : "";
        }

        IEnumerator ArchiveCounter()
        {
            ArchiveOpen = true;
            var k = ArchiveKiosk;
            if (archiveItems == null) BuildArchiveCounter(k);
            RefreshArchiveTags();
            yield return CounterBegin(k);
            var d = Store.Data;
            // Picked out first: the first thing with something new in it, else the Assessment.
            int pick = ArchiveBook.Report;
            for (int i = ArchiveBook.Shards; i >= 0; i--) if (ArchiveBook.Unread(d, i) > 0) pick = i;
            KeeperSay(ArchiveGreeting());
            var introduced = new HashSet<int>();
            yield return null; // the E that opened it doesn't also open a thing
            while (ArchiveOpen)
            {
                for (int i = 0; i < archiveItems.Count; i++) archiveItems[i].SetSelected(i == pick);
                ArchiveSection = pick;
                CounterPicked = ArchiveBook.SectionKeys[pick];
                hud.SetPrompt("A/D choose   E look closer   Esc leave");
                var keys = ReadCounter(archiveItems);
                if (testArchiveSection.HasValue) { pick = Mathf.Clamp(testArchiveSection.Value, 0, archiveItems.Count - 1); testArchiveSection = null; keys.open = true; }
                if (testArchiveClose) { testArchiveClose = false; break; }
                if (keys.hover >= 0 && (keys.moved || keys.click)) pick = keys.hover;
                if (keys.side != 0) pick = Mathf.Clamp(pick + keys.side, 0, archiveItems.Count - 1);
                if (keys.back) break;
                if (keys.open || (keys.click && keys.hover >= 0))
                {
                    if (introduced.Add(pick)) KeeperSay($"folio.{ArchiveBook.SectionKeys[pick]}");
                    yield return ArchiveCloseUp(pick);
                    RefreshArchiveTags();
                    if (!ArchiveOpen) break;
                }
                yield return null;
            }
            foreach (var item in archiveItems) item.SetSelected(false);
            KeeperSay("folio.bye");
            yield return CounterEnd();
            ArchiveOpen = false;
        }

        // One thing up close: the camera in, the focus blur on, and what it holds open, until Esc.
        IEnumerator ArchiveCloseUp(int section)
        {
            var item = archiveItems[section];
            CounterFocus = item.Key;
            var d = Store.Data;
            var k = ArchiveKiosk;
            // The sheet or the book, held up over the counter above the thing, square to his eye; Folio's bubble just over it.
            var toward = -item.transform.forward; // out of the kiosk, to him
            var held = item.transform.position + Vector3.up * 0.36f;
            bool book = section == ArchiveBook.Report;
            // (a sheet is taller than the book: a step further back, aimed at its middle, so the bubble over it shows too)
            var from = held + toward * (book ? 0.66f : 0.74f) + Vector3.up * 0.04f;
            RectTransform shown;
            float half;
            if (book)
            {
                archiveBook.gameObject.SetActive(true);
                archiveBook.transform.position = held;
                archiveBook.transform.rotation = Quaternion.LookRotation(held - from, Vector3.up);
                archiveBook.SetPages(AssessmentPages(d), FirstUnreadPage(d));
                shown = archiveBook.Rect;
                half = archiveBook.HalfHeight;
            }
            else
            {
                archiveSheet.Place(held, from);
                shown = archiveSheet.Rect;
                half = archiveSheet.HalfHeight;
            }
            BubbleAt(held + Vector3.up * (half + 0.03f), BubbleScaleClose);
            yield return CameraTo(from, held - Vector3.up * (book ? 0.04f : 0f), 0.4f); // (the book aimed a little low: clear of his comm box)
            ArchivePick = 0;
            string reading = null; // a note open from the list (its id)
            string talk = null;     // his comm box's context while one of his memories is open
            while (ArchiveOpen)
            {
                Focus(held, shown, counterBubble != null ? counterBubble.Rect : null);
                var keys = ReadCounter(null);
                if (testArchiveClose) { testArchiveClose = false; ArchiveOpen = false; break; }
                if (testArchiveSection.HasValue) break; // (a test's other section: back to the counter, which opens it)
                if (book)
                {
                    hud.SetPrompt("A/D turn the page   Esc put it back");
                    if (keys.side != 0) archiveBook.Turn(keys.side);
                    MarkPagesRead(d);
                    if (keys.back) break;
                }
                else if (section == ArchiveBook.Ledger)
                {
                    hud.SetPrompt("Esc put it back");
                    archiveSheet.ShowNote(StoryLines.Get("archive.sec.ledger"), LedgerText(d));
                    if (keys.back) break;
                }
                else
                {
                    var entries = ArchiveBook.In(d, section);
                    if (reading == null)
                    {
                        hud.SetPrompt(entries.Count > 0 ? "W/S choose   E read   Esc put it back" : "Esc put it back");
                        ArchivePick = Mathf.Clamp(ArchivePick + keys.step, 0, Mathf.Max(0, entries.Count - 1));
                        var rows = new List<string>();
                        foreach (var e in entries)
                            rows.Add((e.read ? "" : $"{StoryLines.Get("archive.new")}  ") +
                                     (section == ArchiveBook.Relay ? $"{StoryLines.Get(ArchiveBook.Tag(d, e.id))}  " : "") + ArchiveBook.Title(e.id));
                        archiveSheet.ShowList(StoryLines.Get($"archive.sec.{ArchiveBook.SectionKeys[section]}"), rows, ArchivePick,
                                              StoryLines.Get($"archive.empty.{ArchiveBook.SectionKeys[section]}"));
                        if (entries.Count == 0 && keys.open) KeeperSay("folio.empty");
                        if (keys.back) break;
                        if (keys.open && entries.Count > 0) reading = entries[ArchivePick].id;
                    }
                    if (reading != null)
                    {
                        hud.SetPrompt("Esc back to the list");
                        var entry = entries.Find(e => e.id == reading);
                        bool firstRead = entry != null && !entry.read;
                        if (entry != null && !entry.read) { entry.read = true; Store.Save(); }
                        if (reading.StartsWith("mem."))
                        {
                            // One of his own memories: he tells it, in his comm box, as before; the note says whose it is.
                            archiveSheet.ShowNote(ArchiveBook.Title(reading), StoryLines.Has("archive.his") ? StoryLines.Get("archive.his") : "");
                            if (talk == null && game.Comm != null)
                            {
                                talk = $"archive.{reading}";
                                game.Comm.SayOver(talk, (reading, StoryLines.Get(reading)));
                                Said.Add(reading);
                                LastLine = reading;
                            }
                        }
                        else archiveSheet.ShowNote(ArchiveBook.Title(reading), NoteText(d, reading, firstRead));
                        if (keys.back)
                        {
                            if (talk != null && game.Comm != null) game.Comm.End(talk);
                            talk = null;
                            reading = null;
                            keys.back = false;
                        }
                    }
                }
                yield return null;
            }
            if (talk != null && game.Comm != null) game.Comm.End(talk);
            archiveSheet.Hide();
            archiveBook.gameObject.SetActive(false);
            Focus(null);
            CounterFocus = "";
            BubbleAt(BubbleSpot(k), BubbleScaleCounter);
            CounterView(k, out var back, out var look);
            yield return CameraTo(back, look, 0.35f);
        }

        // An entry in full, as the screen had it: its words, its source, margin note and signature, and a topic's verdict
        // once all three of its packets are in (and his word on page 11, the first time).
        string NoteText(SaveData d, string id, bool firstRead)
        {
            var sb = new StringBuilder();
            if (ArchiveBook.SectionOf(id) == ArchiveBook.Relay) sb.Append($"<i>{StoryLines.Get(ArchiveBook.Tag(d, id))}</i>\n\n");
            sb.Append($"\"{StoryLines.Get(id)}\"\n");
            foreach (var extra in new[] { ".src", ".margin", ".sig" })
                if (StoryLines.Has(id + extra)) sb.Append($"\n<i>{StoryLines.Get(id + extra)}</i>");
            if (id.Length == 5 && id[0] == 'r' && WorldBook.Rumor(id.Substring(0, 2)) is RumorDef topic && WorldBook.Caught(d, topic.topic) >= 3)
                sb.Append($"\n\n<b>{StoryLines.Get(topic.topic + ".verdict")}</b>");
            return sb.ToString();
        }

        // Assessment 35-014's fourteen pages: the ones found in full, the rest blank but for saying so.
        List<(string, string)> AssessmentPages(SaveData d)
        {
            var pages = new List<(string, string)>();
            for (int p = 1; p <= ArchiveBook.ReportPages; p++)
            {
                string id = $"doc.35014.p{p}";
                if (!ArchiveBook.Has(d, id)) { pages.Add(($"Page {p}", StoryLines.Has("archive.page.missing") ? StoryLines.Get("archive.page.missing") : "Not recovered yet.")); continue; }
                var sb = new StringBuilder(StoryLines.Get(id));
                foreach (var extra in new[] { ".src", ".margin", ".sig" })
                    if (StoryLines.Has(id + extra)) sb.Append($"\n\n<i>{StoryLines.Get(id + extra)}</i>");
                pages.Add(($"Page {p}", sb.ToString()));
            }
            return pages;
        }

        // The first page with something unread (the book opens at its spread).
        static int FirstUnreadPage(SaveData d)
        {
            for (int p = 1; p <= ArchiveBook.ReportPages; p++)
            {
                var e = d.archive.Find(x => x.id == $"doc.35014.p{p}");
                if (e != null && !e.read) return p - 1;
            }
            return 0;
        }

        // The pages showing now are read; page 11's aside, his, the first time.
        void MarkPagesRead(SaveData d)
        {
            if (archiveBook == null || archiveBook.Turning) return;
            foreach (int index in new[] { archiveBook.LeftPage, archiveBook.RightPage })
            {
                if (index < 0) continue;
                string id = $"doc.35014.p{index + 1}";
                var e = d.archive.Find(x => x.id == id);
                if (e == null || e.read) continue;
                e.read = true;
                Store.Save();
                if (StoryLines.Has(id + ".cm") && game.Comm != null)
                {
                    game.Comm.Say(id + ".cm", StoryLines.Get(id + ".cm"), 4f, 0f, CommBox.Kind.Event);
                    Said.Add(id + ".cm");
                    LastLine = id + ".cm";
                }
            }
        }

        // The Ledger's page: the last runs, newest first (as the screen had it).
        string LedgerText(SaveData d)
        {
            var h = d.history;
            if (h.Count == 0) return StoryLines.Get("archive.empty.ledger");
            var sb = new StringBuilder();
            for (int i = h.Count - 1, shown = 0; i >= 0 && shown < 12; i--, shown++)
            {
                var r = h[i];
                var m = MissionBook.Get(r.mission);
                string what = !string.IsNullOrEmpty(r.message) ? r.message : m != null ? $"mission {m.number}, {m.title}" : "";
                string city = string.IsNullOrEmpty(r.city) ? "(the page closed)" : r.city;
                sb.Append($"#{r.runId}   {city}   {Ending(r.end)}{(r.score > 0 ? $"   +{r.score}" : "")}\n      {Cut(what, 44)}\n");
            }
            return sb.ToString().TrimEnd('\n');
        }
    }
}
