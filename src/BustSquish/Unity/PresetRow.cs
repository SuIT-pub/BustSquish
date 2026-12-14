using BustSquish.Unity.Ui;

namespace BustSquish.Unity
{
    /// <summary>One compact preset row: the preset picker, then small buttons at its right (back to the preset when
    /// changed, save as, delete); saving opens a name field with a Save button below it. A message (the last action's
    /// result) follows.</summary>
    internal sealed class PresetRow
    {
        public enum Act { None, Pick, Revert, Save, Delete }

        public struct Result
        {
            public Act Act;
            /// <summary>The picked option (<see cref="Act.Pick"/>).</summary>
            public int Pick;
            /// <summary>The typed name (<see cref="Act.Save"/>).</summary>
            public string Name;
        }

        private bool _naming;
        private string _name = "";
        public string Message = "";

        /// <summary>Closes the name field (after a save that worked, or another action).</summary>
        public void DoneNaming() => _naming = false;

        public Result Draw(Rows rows, string id, string label, string[] options, int selected, string tip,
            bool canRevert, bool canDelete, string suggestedName, string revertTip, string saveTip, string deleteTip)
        {
            var res = new Result { Act = Act.None, Pick = selected, Name = "" };
            int n = 1 + (canRevert ? 1 : 0) + (canDelete ? 1 : 0);
            int pick = rows.Picker(label, id, options, selected, tip, n, out var row);
            if (pick != selected) { res.Act = Act.Pick; res.Pick = pick; _naming = false; Message = ""; }

            int i = 0;
            if (canRevert && Widgets.IconButton(Rows.IconAt(row, i++, n), Widgets.Icon.Revert, revertTip)) { res.Act = Act.Revert; _naming = false; Message = ""; }
            if (Widgets.IconButton(Rows.IconAt(row, i++, n), Widgets.Icon.Save, saveTip))
            {
                _naming = !_naming;
                _name = suggestedName;
                Message = "";
            }
            if (canDelete && Widgets.IconButton(Rows.IconAt(row, i, n), Widgets.Icon.Delete, deleteTip)) { res.Act = Act.Delete; _naming = false; }

            if (_naming)
            {
                const float saveW = 56f;
                _name = rows.Field("New preset", id + "_name", _name,
                    "The new preset's name. A preset of yours with this name is overwritten.", saveW, out var fr);
                if (Widgets.Button(new UnityEngine.Rect(fr.xMax - saveW, fr.y + 1f, saveW, fr.height - 2f), "Save", null, primary: true))
                {
                    res.Act = Act.Save;
                    res.Name = _name;
                }
            }
            if (Message.Length > 0) rows.Paragraph(Message);
            return res;
        }
    }
}
