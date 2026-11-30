using Platuva.Game;
using Platuva.Map;

namespace Platuva.Tutorial
{
    public enum StepKind { Info, Camera, Turn, FastForward, End }
    
    public class TutorialStep
    {
        public StepKind Kind;
        public string Title;
        public string Text;
        // Parties du HUD entourées en doré (phase tuile pour un tour) :
        // "batiments" = frise du haut (joueurs et bâtiments restants), "pioche" = stèle en bas à gauche (tour et tuiles restantes),
        // "tuile" = coupe en bas à droite (la tuile à poser), "actions" = portique en bas (boutons Huttes / Temple / Tour),
        // "chrono" = clepsydre en haut (minuteur, cachée dans le tutoriel)
        public string[] Parts = { };

        public int Move = -1;
        // Turn: build phase
        public string BuildText;
        public string[] BuildParts = { };
        // Hexes marked for the build, and the other build moves accepted (same result, another hex clicked)
        public Hex[] BuildHexes = { };
        public string[] AlsoAccepted = { };
        // Turn: why another build is refused
        public string Refused;
        // Turn: the player must turn the tile at least once
        public bool AskRotation;
        // Turn: played with a special 2-hex tile of the reserve (top right), not the tile drawn
        public bool Reserve;

        // FastForward: moves of TutorialScript.Moves played one after the other, from First to Last included
        public int First, Last;
        // FastForward: once the moves are played, wait for the Suivant button instead of going on alone
        public bool WaitForNext;
        // FastForward: seconds between two moves, 0 for the usual pace
        public float Interval;
        // FastForward with WaitForNext: Suivant only once the player has shown the height map (Tab)
        public bool AskHeatmap;
    }

    
    public static class TutorialScript
    {
        
        const int V = 0, Jungle = 1, Clearing = 2, Sand = 3, Rock = 4, Lake = 5;

        public readonly struct Move
        {
            public readonly string Text;
            public readonly TileDeck.Face Face;
            // A special 2-hex tile of the reserve ("p@rN:q,r,rot|build"): it does not come from the pile, so no face in the deck
            public bool IsReserve => Text.Contains("@r");

            public Move(string text, int terrainA, int terrainB)
            {
                Text = text;
                Face = new TileDeck.Face(terrainA, terrainB);
            }
        }

        
        public static readonly Move[] Moves =
        {
            new Move("0@0,0,0|-", V, V),                // 0  three volcanoes in the middle, how every game starts
            new Move("0@-1,1,2|0,-1,0", Jungle, Clearing), // 1  you: first tile, first hut (founds a village)
            new Move("1@2,-3,4|0,2,-2", Sand, Rock),    // 2  rival: tile and hut
            new Move("0@-2,-1,5|0,-2,1", Jungle, Jungle), // 3  you: tile, hut joining your village
            new Move("1@3,-1,2|3,2,-1", Clearing, Rock), // 4  rival: tile, expansion over rock (village of 2)
            new Move("1@2,1,1|0,3,0", Sand, Jungle),    // 5  rival
            new Move("1@4,-1,5|0,4,0", Clearing, Lake), // 6  rival
            new Move("0@1,-1,1|3,-2,0", Lake, Clearing), // 7  you: eruption crushing one rival hut, expansion over jungle
            new Move("1@-1,-3,4|0,3,-2", Sand, Clearing), // 8  rival
            new Move("1@-2,-1,1|3,2,-2", Rock, Sand),   // 9  rival: eruption, level 2
            new Move("1@1,-4,3|3,1,-2", Jungle, Lake),  // 10 rival
            new Move("1@-1,-3,0|0,2,0", Clearing, Rock), // 11 rival: eruption, level 2
            new Move("1@-1,-3,4|0,5,-1", Sand, Rock),   // 12 rival: eruption on both, level 3 next to your village
            new Move("0@-4,1,0|1,-3,1", Clearing, Sand), // 13 you: tile, temple
            new Move("0@1,1,3|2,-1,-2", Rock, Jungle),  // 14 you: tile, tower on level 3
            // 15 you: special 2-hex tile of the reserve (index 0, Sand and Rock with the "tutorial" seed), hut on the rock:
            // a new village far from every later move, the tile drawn stays for the next turn
            new Move("0@r0:2,-4,0|0,3,-4", Sand, Rock),

            // End of the game, fast forwarded: both players get their 3 temples and 1 tower, a level 3 hex waits for each last tower
            new Move("0@-4,-1,0|0,-3,-1", Jungle, Jungle),  // 16 you: west village B, first hut
            new Move("1@6,-1,4|1,5,0", Clearing, Sand),     // 17 rival: temple of its big village
            new Move("0@-5,0,5|3,-3,-2", Sand, Jungle),     // 18 you: B grows to 3 hexes over jungle
            new Move("1@-1,-5,5|0,-1,-4", Jungle, Jungle),  // 19 rival: north village, first hut
            new Move("0@1,3,2|1,-5,1", Jungle, Jungle),     // 20 you: temple of B
            new Move("1@-3,-3,0|3,0,-5", Jungle, Sand),     // 21 rival: north village grows to 3 hexes
            new Move("0@1,0,3|0,0,2", Rock, Sand),          // 22 you: eruption on the start volcanoes (level 2), south village C
            new Move("1@3,1,4|1,-2,-4", Jungle, Jungle),    // 23 rival: temple of the north village
            new Move("0@-2,3,1|3,1,2", Rock, Lake),         // 24 you: C grows to 3 hexes over jungle
            new Move("1@3,3,3|0,2,2", Jungle, Sand),        // 25 rival: south east village, first hut
            new Move("0@4,2,1|1,0,1", Sand, Rock),          // 26 you: temple of C, your third
            new Move("1@1,-1,4|3,3,2", Clearing, Rock),     // 27 rival: eruption to level 3, south east village grows
            new Move("1@7,-2,2|1,2,4", Lake, Clearing),     // 28 rival: its third temple
            new Move("1@-6,2,5|2,1,0", Rock, Sand),         // 29 rival: its first tower, on level 3, one tower left
            new Move("0@-3,2,4|2,-2,-2", Clearing, Lake),   // 30 you: tile, last tower on level 3 = immediate victory
        };
        
        public static readonly TutorialStep[] Steps =
        {
            new TutorialStep
            {
                Kind = StepKind.Info,
                Title = "Bienvenue sur Platuva",
                Text = "Tu incarnes un dieu qui guide son peuple sur une île en expansion.\n\n" +
                       "Au centre, trois volcans : toutes les parties commencent ainsi. C'est l'apparition d'autres volcans qui va agrandir l'île.\n\n" +
                       "Pendant le tutoriel, pas de minuteur : prends ton temps.",
            },
            new TutorialStep
            {
                Kind = StepKind.Camera,
                Title = "La caméra",
                Text = "Regarde autour de l'île pour prendre en main les commandes :",
            },
            new TutorialStep
            {
                Kind = StepKind.Info,
                Title = "Un tour de jeu",
                Text = "Chaque tour se joue en deux temps :\n\n" +
                       "<b>1. Poser une tuile</b> : au début de chaque tour, tu pioches une tuile composée d'un volcan et de deux terrains aléatoires. Tu dois ensuite la poser là où c'est possible.\n" +
                       "<b>2. Construire</b> : après avoir posé ta tuile, tu es obligé de poser un bâtiment (hutte, temple ou tour) sur une case valide.\n\n" +
                       "Un joueur qui ne peut rien construire après avoir posé sa tuile est éliminé.",
            },
            new TutorialStep
            {
                Kind = StepKind.Turn,
                Move = 1,
                AskRotation = true,
                Title = "Poser une tuile",
                Text = "Chaque tuile vient de la pioche, en bas à gauche : " +
                       "la partie s'arrête quand elle est vide.\n\n" +
                       "Tourne la tuile (<b>R</b> ou <b>clic droit</b>), puis pose-la sur l'emplacement doré, son volcan sur la case rouge. " +
                       "En partie, une tuile peut se poser n'importe où, tant qu'elle touche deux bords de l'île.",
                Parts = new[] { "tuile", "pioche" },
                BuildText = "En haut, la frise montre tes <b>bâtiments restants</b> : 20 huttes, 3 temples et 2 tours.\n\n" +
                            "Choisis <b>Huttes</b> (touche <b>1</b>) et pose une hutte sur la case dorée : tu fondes ton premier village. " +
                            "Une hutte seule se pose toujours au niveau 1. Elle permet de fonder un village n'importe où, sauf sur un volcan.",
                BuildParts = new[] { "batiments", "actions" },
                BuildHexes = new[] { new Hex(-1, 0) },
                Refused = "Pose ta hutte sur la case dorée.",
            },
            new TutorialStep
            {
                Kind = StepKind.FastForward,
                First = 2, Last = 6,
                Title = "Quelques tours plus tard",
                Text = "L'adversaire (en orange) et toi agrandissez l'île à plat petit à petit.\n\n" +
                       "Des huttes qui se touchent forment un <b>village</b>. Pose une hutte contre ton village et tu l'agrandis.",
            },
            new TutorialStep
            {
                Kind = StepKind.Info,
                Title = "Les éruptions",
                Text = "Une tuile peut aussi se poser <b>par-dessus</b> les autres : c'est une éruption, elle monte d'un niveau mais il y a des conditions.\n\n" +
                       "• Son volcan se pose sur un autre volcan.\n" +
                       "• Elle recouvre au moins deux tuiles : jamais exactement une seule tuile.\n" +
                       "• Pas de vide dessous : les trois cases sont au même niveau.\n" +
                       "• Elle écrase les huttes dessous, mais jamais un village entier, ni un temple, ni une tour.",
            },
            new TutorialStep
            {
                Kind = StepKind.Turn,
                Move = 7,
                Title = "Ton éruption",
                Text = "Pose ta tuile sur les cases dorées, volcan sur volcan : " +
                       "elle recouvre deux tuiles différentes et monte au <b>niveau 2</b>.\n\n" +
                       "Elle écrase une hutte orange, mais son village survit grâce à l'autre hutte.",
                Parts = new[] { "tuile" },
                BuildText = "Étends ton village : choisis <b>Huttes</b> (touche <b>1</b>) et clique sur une case Jungle dorée collée à ton village.\n\n" +
                            "Toutes les cases libres de ce même terrain qui touchent ton village reçoivent obligatoirement des huttes, autant que leur niveau.\n\n" +
                            "Attention à ne pas manquer de huttes pour t'étendre.",
                BuildParts = new[] { "actions" },
                BuildHexes = new[] { new Hex(-2, 0), new Hex(-1, -1) },
                AlsoAccepted = new[] { "0@1,-1,1|3,-1,-1" },
                Refused = "Étends ton village sur une case Jungle dorée.",
            },
            new TutorialStep
            {
                Kind = StepKind.FastForward,
                First = 8, Last = 12,
                WaitForNext = true,
                AskHeatmap = true,
                Title = "La montagne grandit",
                Text = "L'adversaire enchaîne les éruptions : une case monte au <b>niveau 3</b>, juste à côté de ton village.\n\n" +
                       "On saute ton tour pour le bien du tutoriel mais c'est bien chacun son tour normalement.\n\n" +
                       "Appuie sur <b>Tab</b> pour afficher la carte des hauteurs : chaque case montre son niveau. " +
                       "Appuie encore sur <b>Tab</b> pour la cacher.",
            },
            new TutorialStep
            {
                Kind = StepKind.Info,
                Title = "Les bâtiments spéciaux",
                Text = "<b>Temple</b> : pour en placer un, il faut une case libre à côté d'un de tes villages d'au moins 3 cases, à n'importe quel niveau.\n\n" +
                       "<b>Tour</b> : il faut une case libre de niveau 3 ou plus, adjacente à un de tes villages.\n\n" +
                       "Un seul temple et une seule tour par village. Une éruption ne peut jamais les recouvrir.\n\n" +
                       "Mais une éruption peut couper ton village en deux : chaque partie peut alors avoir son propre temple. Wouahhh, stratégie !",
            },
            new TutorialStep
            {
                Kind = StepKind.Turn,
                Move = 13,
                Title = "Ton temple",
                Text = "Pose ta tuile sur les cases dorées pour avancer dans ton tour.",
                Parts = new[] { "tuile" },
                BuildText = "Ton village compte 4 cases, donc au moins 3 : choisis <b>Temple</b> (touche <b>2</b>) et pose-le sur la case dorée.",
                BuildParts = new[] { "actions", "batiments" },
                BuildHexes = new[] { new Hex(-3, 1) },
                Refused = "Pose ton temple sur la case dorée.",
            },
            new TutorialStep
            {
                Kind = StepKind.Turn,
                Move = 14,
                Title = "Ta tour",
                Text = "Pose ta tuile sur les cases dorées pour avancer dans ton tour.",
                Parts = new[] { "tuile" },
                BuildText = "La case dorée est au niveau 3 et touche ton village : choisis <b>Tour</b> (touche <b>3</b>) et pose-la dessus.",
                BuildParts = new[] { "actions", "batiments" },
                BuildHexes = new[] { new Hex(-1, -2) },
                Refused = "Pose ta tour sur la case dorée de niveau 3.",
            },
            new TutorialStep
            {
                Kind = StepKind.Turn,
                Move = 15,
                Reserve = true,
                Title = "Les tuiles spéciales",
                Text = "En haut à droite, la réserve garde des <b>tuiles spéciales</b> de 2 hexagones, sans volcan. " +
                       "Chaque joueur peut en jouer <b>une seule</b> par partie, à la place de sa tuile piochée, qui attend alors le tour suivant.\n\n" +
                       "Prends la tuile <b>Sable et Roche</b> avec la touche <b>C</b> (ou clique dessus), puis pose-la sur les deux cases colorées : " +
                       "le <b>Sable</b> sur la case jaune, la <b>Roche</b> sur la case grise (<b>R</b> pour la tourner). " +
                       "Elle se pose toujours au niveau 1, en touchant l'île, jamais par-dessus d'autres tuiles.",
                Parts = new[] { "reserve" },
                BuildText = "Une tuile spéciale, c'est de la place libre loin des autres : fonde un nouveau village.\n\n" +
                            "Choisis <b>Huttes</b> (touche <b>1</b>) et pose une hutte sur la case dorée.",
                BuildParts = new[] { "actions" },
                BuildHexes = new[] { new Hex(3, -4) },
                Refused = "Pose ta hutte sur la case dorée.",
            },
            new TutorialStep
            {
                Kind = StepKind.Info,
                Title = "Comment gagner la partie",
                Text = "<b>Victoire immédiate</b> : le premier à poser tous ses bâtiments de <b>deux types</b> gagne " +
                       "(par exemple ses 3 temples et ses 2 tours, ou ses 2 tours et toutes ses huttes, même si certaines ont été détruites depuis).\n\n" +
                       "<b>Fin de la pioche</b> : quand les 48 tuiles sont posées, on compare les temples, puis les tours, puis les huttes posés : celui qui en a posé le plus gagne.\n\n" +
                       "<b>Élimination</b> : un joueur qui ne peut plus rien construire est éliminé, le dernier en jeu gagne.",
                Parts = new[] { "batiments", "pioche" },
            },
            new TutorialStep
            {
                Kind = StepKind.FastForward,
                First = 16, Last = 29,
                Interval = 0.35f,
                WaitForNext = true,
                Title = "La fin de la partie",
                Text = "Bien plus tard… Chacun a construit ses <b>3 temples</b> et <b>une tour</b>.\n\n" +
                       "Regarde la frise : l'adversaire et toi n'avez plus qu'<b>une seule tour</b> à poser. " +
                       "Le premier qui la pose gagne… et c'est ton tour !",
                Parts = new[] { "batiments" },
            },
            new TutorialStep
            {
                Kind = StepKind.Turn,
                Move = 30,
                Title = "Le dernier tour",
                Text = "Pose ta tuile sur les cases dorées, son volcan sur la case rouge.",
                Parts = new[] { "tuile" },
                BuildText = "La case dorée est au niveau 3 et touche ton village de l'ouest, qui n'a pas encore de tour : " +
                            "choisis <b>Tour</b> (touche <b>3</b>) et pose ta dernière tour.\n\n" +
                            "3 temples et 2 tours : deux types de bâtiments épuisés, <b>victoire immédiate</b> !",
                BuildParts = new[] { "actions", "batiments" },
                BuildHexes = new[] { new Hex(-2, -2) },
                Refused = "Pose ta dernière tour sur la case dorée de niveau 3.",
            },
            new TutorialStep
            {
                Kind = StepKind.End,
                Title = "Tu es prêt !",
                Text = "Tu connais toutes les règles de Platuva.\n\n" +
                       "En ligne, chaque tour est limité par un chronomètre, en haut de l'écran : si le temps s'écoule, " +
                       "le jeu joue ton tour à ta place.\n\n" +
                       "Crée une partie depuis le menu, bonne chance !",
            },
        };
    }
}
