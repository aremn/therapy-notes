namespace AudioRecorderTrayApp
{
    /// <summary>
    /// Decides when a call begins. A call lasts while its program holds the microphone, even if nobody speaks
    /// or the browser shows another tab, so the user is asked about each call once.
    /// </summary>
    public sealed class CallTracker
    {
        // A program lets the microphone go for a moment when the user switches to a headset.
        private const int ChecksToEnd = 3;

        private string? _program;
        private int _missed;

        /// <summary>Returns true when a new call begins.</summary>
        /// <param name="calling">The program in which a call is heard now.</param>
        /// <param name="capturing">All programs that hold the microphone, silent ones too.</param>
        public bool Update(string? calling, IReadOnlySet<string> capturing)
        {
            if (_program != null)
            {
                _missed = capturing.Contains(_program) ? 0 : _missed + 1;
                if (_missed < ChecksToEnd)
                    return false;
            }

            _program = calling;
            _missed = 0;
            return calling != null;
        }
    }
}
