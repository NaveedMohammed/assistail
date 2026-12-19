using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;

namespace Assistail
{
    /// <summary>One thing the showcase can play: a button on the board and (maybe) a step of the tour.</summary>
    public sealed record DemoItem(string Id, string Group, string Emoji, string Label, string Caption, double Seconds = 8);

    /// <summary>
    /// C10: the list of demos and the tour order. Pure data (no UI), so it can be tested. Captions may use
    /// {name}, {chat}, {trick}, {clip}, {snip} and {showcase}, filled in by <see cref="Showcase"/>.
    /// </summary>
    public static class ShowcaseCatalog
    {
        public static readonly string[] Groups = { "Tricks", "Play", "Claude", "Reminders", "Usage", "Weather", "Buddies" };

        public static readonly IReadOnlyList<DemoItem> Items = new List<DemoItem>
        {
            // ---- tricks (his own trick list is added in front of these, see Showcase.Board)
            new("leave", "Tricks", "🙈", "Go away & come back",
                "Say \"go away\" in the chat (or use the menu) and {name} walks off the screen. \"come back\" brings him back.", 12),
            new("sleep", "Tricks", "💤", "Nap",
                "Left alone for a while, {name} dozes off. Any click wakes him up.", 6),

            // ---- play
            new("butterfly", "Play", "🦋", "Butterfly",
                "Now and then a butterfly visits and {name} plays with it.", 12),
            new("chase", "Play", "🖱", "Chase the pointer",
                "{name} chases your mouse pointer around the taskbar for a few seconds.", 10),
            new("untie", "Play", "🧣", "Untie the cloth",
                "{name} gets the cloth off. Pick it up and {name} runs from it; drop it by the paw and it goes back on.", 12),
            new("lick", "Play", "👅", "Lick the pointer",
                "Rest the pointer near {name}'s face for a moment: a quick lick.", 5),
            new("drag", "Play", "✋", "Drag him around",
                "Grab {name} and move him anywhere along the taskbar. He stays where you put him.", 7),

            // ---- Claude
            new("chat", "Claude", "💬", "Chat",
                "Click {name} (or press {chat}) to chat with Claude through your own Claude Code. Nothing is sent in the showcase.", 9),
            new("thinking", "Claude", "🤔", "Thinking & talking",
                "While Claude works on an answer {name} thinks, then talks as the reply streams in.", 9),
            new("alert_done", "Claude", "✅", "Claude Code finished",
                "When a Claude Code session finishes, {name} tells you. Click him to jump straight to that terminal.", 9),
            new("alert_needs", "Claude", "🔔", "Claude needs you",
                "When Claude Code needs your permission, {name} jumps up and asks you to have a look.", 9),
            new("drop", "Claude", "📎", "Drop files on him",
                "Drop files on {name} to ask about them, or a folder to open Claude Code right there.", 8),
            new("clipboard", "Claude", "📋", "Clipboard & snip",
                "Copy something and press {clip}, or press {snip} to snip part of the screen: the chat opens with it attached.", 8),

            // ---- reminders (extras): the five attention levels
            new("att1", "Reminders", "💧", "1 · Subtle",
                "Reminders come from Extras packs. Level 1 is a plain bubble that doesn't bother you.", 7),
            new("att2", "Reminders", "🧘", "2 · Normal",
                "Level 2: the bubble bounces a little so you notice it.", 7),
            new("att3", "Reminders", "🚶", "3 · He walks over",
                "Level 3: {name} walks toward the middle of the taskbar with a bigger bubble, then goes back.", 10),
            new("att4", "Reminders", "📌", "4 · Paw with a sign",
                "Level 4: a big paw slides up from the taskbar holding the reminder on a sign.", 10),
            new("att5", "Reminders", "🐾", "5 · Boop!",
                "Level 5: the paw boops the screen and leaves a paw print. Ignore a reminder and it can come back a bit louder.", 9),
            new("pomodoro", "Reminders", "🍅", "Pomodoro",
                "The Pomodoro pack runs focus and break rounds; {name} keeps quiet while you focus.", 7),

            // ---- usage (made-up numbers)
            new("usage_bowl", "Usage", "🥣", "Bowl: full → empty",
                "The usage pack's bowl empties as you use your Claude Code 5-hour limit. (Made-up numbers here.)", 10),
            new("usage_card", "Usage", "📊", "Hover card",
                "Hover the bowl to see both limits and when they reset.", 8),
            new("usage_alert", "Usage", "⚠", "Almost out",
                "Near the limit, a paw holds up a sign so you can wrap up in time.", 10),
            new("usage_refill", "Usage", "✨", "Refill",
                "When the 5-hour window resets, the bowl refills with sparkles and {name} hops.", 7),

            // ---- weather (made-up weather)
            new("weather_sun", "Weather", "☀", "Sunny",
                "The weather pack shows the weather outside. On sunny days {name} basks in the sun.", 7),
            new("weather_rain", "Weather", "☂", "Rain",
                "When it rains, {name} pops open his umbrella for a moment. The rain falls only around him.", 11),
            new("weather_thunder", "Weather", "⛈", "Thunder",
                "A thunderstorm: the umbrella, rain and a flash now and then.", 11),
            new("weather_snow", "Weather", "❄", "Snow",
                "Snow or cold: {name} wraps up in his blanket and stays cosy while it lasts.", 10),
            new("weather_cold", "Weather", "🧣", "Cold",
                "Below 5° (you can change it) the blanket comes out even without snow.", 7),
            new("weather_fog", "Weather", "🌫", "Fog",
                "In fog a low mist drifts around {name} and he squints into it.", 8),
            new("weather_cloudy", "Weather", "☁", "Cloudy",
                "Clouds float beside {name}, each bobbing on its own. Partly cloudy shows the sun peeking out.", 6),
            new("weather_partly", "Weather", "⛅", "Partly cloudy",
                "The sun peeks out from behind a cloud.", 5),
            new("weather_night", "Weather", "🌙", "Clear night",
                "On a clear night a sleepy moon keeps {name} company.", 5),
            new("weather_rainbow", "Weather", "🌈", "Rain stopped",
                "Right after the rain stops: a rainbow, and a happy hop.", 6),
            new("weather_card", "Weather", "🌡", "Hover card",
                "Hover the weather icon for now, feels-like and the next five hours. Click it and {name} tells you the forecast.", 8),
            new("weather_tip", "Weather", "🚶", "Tips",
                "On nice days {name} suggests a walk; he also mentions high UV, heat, and rain on the way.", 8),
        };

        /// <summary>The tour: a good order, about two minutes. Items a buddy can't do are skipped.</summary>
        public static readonly string[] Tour =
        {
            "trick:wave", "chat", "thinking", "alert_done", "alert_needs",
            "att3", "att4", "att5",
            "usage_bowl", "usage_card", "usage_refill",
            "weather_rain", "weather_snow", "weather_sun",
            "butterfly", "untie", "buddy:*", "leave",
        };

        /// <summary>Captions for his own tricks (the board shows every trick he has).</summary>
        public static readonly Dictionary<string, string> TrickCaptions = new()
        {
            ["wave"] = "Hi! {name} sits on your taskbar. Right-click him → Tricks, or press {trick} for the next trick.",
            ["shake_head"] = "Tricks and little quirks happen on their own now and then; Settings says how often.",
            ["jump"] = "A happy jump.",
            ["stretch_yawn"] = "A big stretch and a yawn.",
            ["tail_chase"] = "He chases his own tail.",
            ["look_roar"] = "He looks around, then gives a tiny roar.",
            ["walk_around"] = "He takes a little walk along the taskbar.",
        };

        public static DemoItem? Find(string id) => Items.FirstOrDefault(i => i.Id == id);
    }

    /// <summary>What the showcase needs from the app (wired up in App).</summary>
    public sealed class ShowcaseHost
    {
        public Action ShowChat = () => { };
        public Func<ChatWindow?> Chat = () => null;
        public Action<Buddy> SwitchBuddy = _ => { };
        public Action<string> OpenExtras = _ => { };
        public Func<int, string> HotkeyText = _ => "";
    }

    /// <summary>
    /// C10: plays the demos and the tour. Everything is pretend: made-up numbers, no messages sent, no reminders counted
    /// or snoozed, no settings changed for good. <see cref="End"/> puts him back exactly as he was.
    /// </summary>
    public sealed class Showcase
    {
        public const string Tag = "showcase";
        private const string ChatExample = "What does this error mean, and how do I fix it?";

        private readonly Settings _settings;
        private readonly LionWindow _lion;
        private readonly Extras.ExtrasEngine? _extras;
        private readonly Usage.UsageFeature? _usage;
        private readonly ShowcaseHost _host;
        /// <summary>B7: the weather feature (its demos play even when the pack isn't installed).</summary>
        public Weather.WeatherFeature? Weather { get; set; }
        private readonly List<DispatcherTimer> _timers = new();

        private string _startBuddy = "lion";
        private bool _startAway, _startChatOpen, _chatShown;

        public bool Active { get; private set; }

        public Showcase(Settings settings, LionWindow lion, Extras.ExtrasEngine? extras, Usage.UsageFeature? usage, ShowcaseHost host)
        {
            _settings = settings; _lion = lion; _extras = extras; _usage = usage; _host = host;
        }

        // ------------------------------------------------------------------ begin / end

        public void Begin()
        {
            if (Active) return;
            Active = true;
            _startBuddy = _lion.Buddy.Id;
            _startAway = _lion.IsAway;
            _startChatOpen = _host.Chat()?.IsVisible ?? false;
            _chatShown = false;
            _lion.Presenting = true;
            if (_startAway) _lion.Return();
            App.Log("Showcase: begin");
        }

        public void End()
        {
            if (!Active) return;
            Active = false;
            StopTimers();
            _usage?.DemoEnd();
            Weather?.DemoEnd();
            _extras?.StopDemo(Tag);
            if (_chatShown && _host.Chat() is { } chat)
            {
                chat.ClearDemoText(ChatExample);
                if (!_startChatOpen) chat.Hide();
            }
            if (_lion.Buddy.Id != _startBuddy) _host.SwitchBuddy(Buddy.Find(_startBuddy));
            _lion.SettleDown();
            if (_startAway) _lion.Leave();
            else if (_lion.IsAway) _lion.Return();
            _lion.Presenting = false;
            App.Log("Showcase: end");
        }

        // ------------------------------------------------------------------ what can be shown

        /// <summary>The board: group → items, for the current buddy (his tricks first, then what he can do).</summary>
        public List<DemoItem> Board()
        {
            var list = new List<DemoItem>();
            foreach (var (id, label) in _lion.TrickList)
            {
                if (id is "chase" or "butterfly" or "untie") continue;          // under Play
                string emoji = id switch { "wave" => "👋", "shake_head" => "🙃", "jump" => "🦘", "stretch_yawn" => "🥱", "tail_chase" => "🌀", "look_roar" => _lion.Buddy.Emoji, "walk_around" => "🚶", _ => "⭐" };
                ShowcaseCatalog.TrickCaptions.TryGetValue(id, out var cap);
                list.Add(new DemoItem("trick:" + id, "Tricks", emoji, label.Replace("&&", "&"), cap ?? label.Replace("&&", "&") + ".", id == "walk_around" ? 10 : 6));
            }
            list.AddRange(ShowcaseCatalog.Items.Where(Available));
            foreach (var b in new[] { Buddy.Lion }.Concat(Buddy.Installed()).Where(b => b.IsUsable && b.Id != _lion.Buddy.Id))
                list.Add(new DemoItem("buddy:" + b.Id, "Buddies", b.Emoji, $"Switch to the {b.Name.ToLowerInvariant()}",
                    $"Buddies come as packs from Extras; each has his own look, tricks and lines. Here's the {b.Name.ToLowerInvariant()}.", 8));
            if (!Buddy.Installed().Any())
                list.Add(new DemoItem("get_buddies", "Buddies", "🐱", "Get the cat",
                    "More buddies come from Extras. The calico cat is the first one.", 4));
            return list;
        }

        private bool Available(DemoItem i) => i.Id switch
        {
            "untie" => _lion.Buddy.Has("cloth"),
            "lick" => _lion.Buddy.Has("lick"),
            "usage_bowl" or "usage_card" or "usage_alert" or "usage_refill" => _usage != null,
            _ when i.Id.StartsWith("weather_") => Weather != null,
            "att1" or "att2" or "att3" or "att4" or "att5" or "pomodoro" => _extras != null,
            _ => true,
        };

        /// <summary>The tour for the current buddy: the catalog order, minus what he can't do.</summary>
        public List<DemoItem> TourSteps()
        {
            var board = Board();
            var steps = new List<DemoItem>();
            foreach (var id in ShowcaseCatalog.Tour)
            {
                var item = id == "buddy:*" ? board.FirstOrDefault(b => b.Id.StartsWith("buddy:")) : board.FirstOrDefault(b => b.Id == id);
                if (item != null) steps.Add(item);
            }
            return steps;
        }

        public string Fill(string text) => text
            .Replace("{name}", _settings.NameOrDefault)
            .Replace("{chat}", KeyOr(HotkeyService.ChatId, "the chat shortcut"))
            .Replace("{trick}", KeyOr(HotkeyService.TrickId, "the trick shortcut"))
            .Replace("{clip}", KeyOr(HotkeyService.ClipboardId, "the clipboard shortcut"))
            .Replace("{snip}", KeyOr(HotkeyService.SnipId, "the snip shortcut"))
            .Replace("{showcase}", KeyOr(HotkeyService.ShowcaseId, "the menu"));

        private string KeyOr(int id, string fallback) => _host.HotkeyText(id) is { Length: > 0 } k ? k : fallback;

        // ------------------------------------------------------------------ playing

        /// <summary>Plays one demo. Whatever the last one left on screen (card, paw, bowl numbers) is cleared first.</summary>
        public void Play(DemoItem item)
        {
            if (!Active) Begin();
            StopTimers();
            _usage?.DemoHideCard();
            Weather?.DemoHideCard();
            if (!item.Id.StartsWith("weather_")) Weather?.DemoEnd();
            _extras?.StopDemo(Tag);
            if (_lion.IsAway && item.Id != "leave") _lion.Return();
            App.Log("Showcase: " + item.Id);
            string name = _settings.NameOrDefault;
            string id = item.Id;

            if (id.StartsWith("trick:")) { _lion.DoTrick(id[6..]); return; }
            if (id.StartsWith("buddy:")) { _host.SwitchBuddy(Buddy.Find(id[6..])); return; }
            switch (id)
            {
                case "leave":
                    _lion.Leave();
                    After(6.5, () => _lion.Return());
                    break;
                case "sleep": _lion.DoTrick("sleep"); break;
                case "butterfly": case "chase": _lion.DoTrick(id); break;
                case "untie": _lion.DoTrick("untie_success"); break;
                case "lick": _lion.DoTrick("lick_front"); break;
                case "drag": _lion.Say($"Grab me and drag me along the taskbar ✋ I'll stay where you put me.", 7, Tag); break;

                case "chat":
                    _host.ShowChat();
                    _chatShown = true;
                    _host.Chat()?.PrefillForDemo(ChatExample);
                    break;
                case "thinking":
                    _lion.ChatThinking();
                    After(3.5, () => _lion.ChatTalking());
                    After(7, () => _lion.ChatDone(true));
                    break;
                case "alert_done":
                    _lion.Alert("happy", "Done! ✅ my-app\nAdded the login page and its tests.", 9, Tag);
                    break;
                case "alert_needs":
                    _lion.Alert("jump", "🔔 Claude needs you in my-app\nAllow it to run the tests?", 9, Tag);
                    break;
                case "drop":
                    _lion.Say("Drop files on me to ask about them 📎\nDrop a folder and I open Claude Code there 🚀", 8, Tag);
                    break;
                case "clipboard":
                    _lion.Say(Fill("Copy something, then press {clip} 📋\nOr {snip} to snip part of the screen ✂"), 8, Tag);
                    break;

                case "att1": _extras?.Demo(1, "Time for a sip of water 💧", null, Tag); break;
                case "att2": _extras?.Demo(2, "Stretch break! 🧘 Stand up for a minute.", "stretch_yawn", Tag); break;
                case "att3": _extras?.Demo(3, "Eyes off the screen for 20 seconds 👀\nLook at something far away.", null, Tag); break;
                case "att4": _extras?.Demo(4, "Time to stand up\nand move a little 🚶", null, Tag); break;
                case "att5": _extras?.Demo(5, "You skipped two breaks.\nTake one now ☕", null, Tag); break;
                case "pomodoro": _lion.Say("🍅 Focus time: 25 minutes.\nI'll keep quiet, then tell you when it's break time.", 7, Tag); break;

                case "usage_bowl":
                    double[] steps = { 8, 35, 55, 74, 92, 100 };
                    for (int i = 0; i < steps.Length; i++) { double pct = steps[i]; After(i * 1.4, () => _usage?.DemoShow(pct)); }
                    break;
                case "usage_card":
                    _usage?.DemoCard(64);
                    After(7, () => _usage?.DemoHideCard());
                    break;
                case "usage_alert":
                    _usage?.DemoShow(96);
                    _extras?.Demo(4, "Almost out: 96% of\nyour Claude limit used.", null, Tag, $"Resets at {DateTime.Now.AddHours(2.5):t}");
                    break;
                case "usage_refill": _usage?.DemoRefill(); break;

                case "weather_sun": Weather?.DemoShow("sun"); break;
                case "weather_rain": Weather?.DemoShow("rain"); break;
                case "weather_thunder": Weather?.DemoShow("thunder"); break;
                case "weather_snow": Weather?.DemoShow("snow"); break;
                case "weather_cold": Weather?.DemoShow("cold"); break;
                case "weather_fog": Weather?.DemoShow("fog"); break;
                case "weather_cloudy": Weather?.DemoShow("cloudy"); break;
                case "weather_partly": Weather?.DemoShow("partly"); break;
                case "weather_night": Weather?.DemoShow("night"); break;
                case "weather_rainbow": Weather?.DemoShow("rainbow"); break;
                case "weather_card":
                    Weather?.DemoCard("rain");
                    After(7, () => Weather?.DemoHideCard());
                    break;
                case "weather_tip": Weather?.DemoTip(); break;

                case "get_buddies": _host.OpenExtras("available"); break;
            }
        }

        private void After(double seconds, Action act)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Max(0.01, seconds)) };
            t.Tick += (_, _) => { t.Stop(); _timers.Remove(t); if (Active) act(); };
            _timers.Add(t);
            t.Start();
        }

        private void StopTimers()
        {
            foreach (var t in _timers) t.Stop();
            _timers.Clear();
        }
    }
}
