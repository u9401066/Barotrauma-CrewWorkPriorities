#if CLIENT
// 2.25.0 W2 (<StockFixes assign>): the cabinet the player has open or stands at, on the Logistics tab. The buttons say the same
// "!cabinet …" a player types: in single player it runs here at once and the answer stands under the row; in multiplayer it goes
// to the server as chat (no message of our own, so any CWP server from 2.25.0 on understands it) and the answer comes back as chat.
// It is not a setting: nothing waits for 套用, and every player of the crew may use it, as the command. Whole file client only (R28).
using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The settings window's row for the cabinet at hand.</summary>
    internal static partial class SettingsWindow
    {
        /// <summary>The kind picked in the drop-down (kept while the lists are rebuilt).</summary>
        private static StoreKind cabinetKind = StoreKind.Weapon;

        /// <summary>The last answer (single player; "" none), shown under the row.</summary>
        private static string cabinetAnswer = "";

        /// <summary>The row on the Logistics tab: the kind and the buttons, a note where the answer appears, and the answer.</summary>
        private static void AddCabinet(GUIListBox list)
        {
            if (GameMain.GameSession?.IsRunning != true || Character.Controlled == null) { return; }
            AddHeader(list, Text("cwpmenu.cabinet", "你打開或站在旁邊的櫃子"));
            var line = new GUILayoutGroup(new RectTransform(new Vector2(1f, 0f), list.Content.RectTransform) { MinSize = new Point(0, RowHeight) },
                isHorizontal: true, childAnchor: Anchor.CenterLeft) { RelativeSpacing = 0.01f };
            var kinds = (StoreKind[])Enum.GetValues(typeof(StoreKind));
            var drop = new GUIDropDown(new RectTransform(new Vector2(0.24f, 0.9f), line.RectTransform), elementCount: 8);
            foreach (var k in kinds) { drop.AddItem(PhraseTexts.Line("storage.kind." + Storage.KindId(k), Languages.Here) ?? Storage.KindName(k), k); }
            drop.Select(Array.IndexOf(kinds, cabinetKind));
            drop.OnSelected = (c, o) =>
            {
                if (o is StoreKind k) { cabinetKind = k; }
                return true;
            };
            CabinetButton(line, "cwpmenu.cabinet.set", "放這個", () => Storage.KindId(cabinetKind));
            CabinetButton(line, "cwpmenu.cabinet.what", "它放什麼？", () => "");
            CabinetButton(line, "cwpmenu.cabinet.forget", "不指定了", () => "forget");
            CabinetButton(line, "cwpmenu.cabinet.list", "指定過的", () => "list");
            CabinetButton(line, "cwpmenu.cabinet.wrong", "放錯的", () => "wrong");
            AddNote(list, GameMain.NetworkMember != null ? Text("cwpmenu.cabinet.chat", "馬上生效；回答在聊天裡。要放幾種就打字：!櫃子 武器 彈藥。")
                : cabinetAnswer.Length > 0 ? cabinetAnswer : Text("cwpmenu.cabinet.now", "馬上生效，不用按「套用」。"));
        }

        /// <summary>One button of the row.</summary>
        private static void CabinetButton(GUILayoutGroup line, string tag, string zhTw, Func<string> words) =>
            new GUIButton(new RectTransform(new Vector2(0.135f, 0.9f), line.RectTransform), Text(tag, zhTw), style: "GUIButtonSmall")
            {
                OnClicked = (b, o) => Guard("指定櫃子", () => AskCabinet(words())),
            };

        /// <summary>Says the command: here in single player, as chat to the server in multiplayer.</summary>
        private static void AskCabinet(string words)
        {
            if (GameMain.Client is GameClient client)
            {
                client.SendChatMessage(("!cabinet " + words).TrimEnd());
                return;
            }
            if (Character.Controlled is not Character player) { return; }
            Storage.CabinetCommand(player, words, answer => cabinetAnswer = answer);
            generation++;
            Refill();
        }
    }
}
#endif
