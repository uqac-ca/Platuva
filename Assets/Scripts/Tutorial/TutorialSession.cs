using System;
using System.Collections.Generic;
using Platuva.Game;

namespace Platuva.Tutorial
{
    // Turn session of the tutorial: two players (the rules need two), no timer
    // The director decides when the player may play (Interactive) and adds the scripted moves of the other turns itself
    // A move sent by the player only goes into the log if the director accepts it, else GameLoop plays the turn again
    public class TutorialSession : ITurnSession
    {
        public const int You = 0;
        public const int Rival = 1;

        readonly List<string> moves = new List<string>();

        // Asked for each move the player sends, false keeps it out of the log
        public Func<string, bool> Validate;
        // True while the player has to play a turn
        public bool Interactive;
        // Player shown as "to play" in the HUD (the rival while its turns are replayed)
        public int Current = You;

        public bool InGame => true;
        public string GameId => "tutorial";
        public IReadOnlyList<string> Moves => moves;
        public int PlayerCount => 2;
        public int CurrentPlayer => Current;
        public bool IsMyTurn => Interactive;
        public string Seed => "tutorial";
        public int TurnSeconds => 0;
        public DateTime? TurnEndsUtc => null;

        // Shown to the player, so the texts stay in French
        public string PlayerName(int player) => player == You ? "Joueur" : "Adversaire";

        public void SubmitMove(string payload)
        {
            if (Validate == null || Validate(payload)) moves.Add(payload);
        }

        // Scripted move (setup, the rival, our fast forwarded turns)
        public void Append(string payload) => moves.Add(payload);

        public void SetLive(string live) { }
        public string LiveOf(int player) => null;
    }
}
