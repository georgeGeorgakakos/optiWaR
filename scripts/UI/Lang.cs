using System.Collections.Generic;

namespace Rts.UI;

/// <summary>
/// Menu language. English text is the key; Greek translations live in the table below.
/// Anything missing from the table shows in English.
/// </summary>
public static class Lang
{
    /// <summary>Upper case the Greek way: accents are dropped from capitals.</summary>
    public static string Upper(string s)
    {
        var up = s.ToUpperInvariant().Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(up.Length);
        foreach (var c in up)
            if (c != '\u0301' && c != '\u0300' && c != '\u0342') sb.Append(c);
        return sb.ToString().Normalize(System.Text.NormalizationForm.FormC);
    }

    public static string T(string english) =>
        Settings.Language == "el" && Greek.TryGetValue(english, out var g) ? g : english;

    private static readonly Dictionary<string, string> Greek = new()
    {
        // Main menu
        ["CONTINUE"] = "ΣΥΝΕΧΕΙΑ",
        ["CAMPAIGN"] = "ΕΚΣΤΡΑΤΕΙΑ",
        ["SKIRMISH"] = "ΑΨΙΜΑΧΙΑ",
        ["LOAD GAME"] = "ΦΟΡΤΩΣΗ",
        ["ENCYCLOPEDIA"] = "ΕΓΚΥΚΛΟΠΑΙΔΕΙΑ",
        ["SETTINGS"] = "ΡΥΘΜΙΣΕΙΣ",
        ["ABOUT"] = "ΣΧΕΤΙΚΑ",
        ["QUIT"] = "ΕΞΟΔΟΣ",
        ["BACK"] = "ΠΙΣΩ",
        ["Resume your last battle"] = "Συνέχισε την τελευταία μάχη",
        ["Five missions on the coast"] = "Πέντε αποστολές στην ακτή",
        ["Battle the computer"] = "Μάχη με τον υπολογιστή",
        ["Open a saved battle"] = "Άνοιξε αποθηκευμένη μάχη",
        ["Every unit and building"] = "Όλες οι μονάδες και τα κτίρια",
        ["Graphics, sound, controls"] = "Γραφικά, ήχος, χειρισμός",
        ["The creator"] = "Ο δημιουργός",
        ["Leave the game"] = "Έξοδος από το παιχνίδι",
        ["REAL-TIME STRATEGY"] = "ΣΤΡΑΤΗΓΙΚΗ ΠΡΑΓΜΑΤΙΚΟΥ ΧΡΟΝΟΥ",
        ["LIVE BATTLE"] = "ΖΩΝΤΑΝΗ ΜΑΧΗ",
        ["Wins"] = "Νίκες",
        ["Losses"] = "Ήττες",
        ["Campaign"] = "Εκστρατεία",
        ["Commander"] = "Διοικητής",
        // Skirmish
        ["YOUR FACTION"] = "Η ΦΑΤΡΙΑ ΣΟΥ",
        ["ENEMY"] = "ΕΧΘΡΟΣ",
        ["BATTLEFIELD"] = "ΠΕΔΙΟ ΜΑΧΗΣ",
        ["DIFFICULTY"] = "ΔΥΣΚΟΛΙΑ",
        ["STARTING OIL"] = "ΑΡΧΙΚΟ ΠΕΤΡΕΛΑΙΟ",
        ["START BATTLE"] = "ΕΝΑΡΞΗ ΜΑΧΗΣ",
        ["Easy"] = "Εύκολο",
        ["Normal"] = "Κανονικό",
        ["Hard"] = "Δύσκολο",
        ["Brutal"] = "Ανελέητο",
        ["Aggressive — attacks early"] = "Επιθετικός — επιτίθεται νωρίς",
        ["Defensive — builds up first"] = "Αμυντικός — χτίζει πρώτα",
        // Campaign
        ["MISSION"] = "ΑΠΟΣΤΟΛΗ",
        ["BRIEFING"] = "ΕΝΗΜΕΡΩΣΗ",
        ["OBJECTIVE"] = "ΣΤΟΧΟΣ",
        ["START MISSION"] = "ΕΝΑΡΞΗ ΑΠΟΣΤΟΛΗΣ",
        ["Locked"] = "Κλειστή",
        ["Completed"] = "Ολοκληρώθηκε",
        // Load
        ["LOAD"] = "ΦΟΡΤΩΣΗ",
        ["DELETE"] = "ΔΙΑΓΡΑΦΗ",
        ["Empty slot"] = "Κενή θέση",
        ["Autosave"] = "Αυτόματη αποθήκευση",
        // Settings
        ["VIDEO"] = "ΕΙΚΟΝΑ",
        ["AUDIO"] = "ΗΧΟΣ",
        ["GAMEPLAY"] = "ΠΑΙΧΝΙΔΙ",
        ["CONTROLS"] = "ΧΕΙΡΙΣΜΟΣ",
        ["INTERFACE"] = "ΔΙΕΠΑΦΗ",
        ["Fullscreen"] = "Πλήρης οθόνη",
        ["Display mode"] = "Λειτουργία οθόνης",
        ["Windowed"] = "Σε παράθυρο",
        ["Exclusive fullscreen"] = "Αποκλειστική πλήρης οθόνη",
        ["Vertical sync"] = "Κατακόρυφος συγχρονισμός",
        ["Window size"] = "Μέγεθος παραθύρου",
        ["Graphics quality"] = "Ποιότητα γραφικών",
        ["Master volume"] = "Γενική ένταση",
        ["Music volume"] = "Ένταση μουσικής",
        ["Effects volume"] = "Ένταση εφέ",
        ["Game speed"] = "Ταχύτητα παιχνιδιού",
        ["Language"] = "Γλώσσα",
        ["Your name"] = "Το όνομά σου",
        ["Scroll at screen edges"] = "Κύλιση στις άκρες",
        ["Anti-aliasing"] = "Εξομάλυνση ακμών",
        ["Upscaling"] = "Κλιμάκωση εικόνας",
        ["Render scale"] = "Ανάλυση απόδοσης",
        ["Reflections"] = "Αντανακλάσεις",
        ["Global illumination"] = "Καθολικός φωτισμός",
        ["Colour grading"] = "Χρωματική διόρθωση",
        ["Picture style"] = "Στυλ εικόνας",
        ["Classic"] = "Κλασικό",
        ["Natural"] = "Φυσικό",
        ["HDR output"] = "Έξοδος HDR",
        ["Auto"] = "Αυτόματο",
        ["On"] = "Ναι",
        ["Off"] = "Όχι",
        ["Native resolution"] = "Εγγενής ανάλυση",
        ["Keep the mouse inside the window"] = "Το ποντίκι μένει μέσα στο παράθυρο",
        ["Middle-drag pulls the map (instead of moving the camera)"] = "Σύρσιμο με μεσαίο πλήκτρο: τραβάει τον χάρτη (αντί να κινεί την κάμερα)",
        ["Camera speed"] = "Ταχύτητα κάμερας",
        ["Show FPS counter"] = "Ένδειξη FPS",
        ["Low"] = "Χαμηλή",
        ["Medium"] = "Μέτρια",
        ["High"] = "Υψηλή",
        ["Ultra"] = "Μέγιστη",
        ["Slow"] = "Αργή",
        ["Fast"] = "Γρήγορη",
        ["Very fast"] = "Πολύ γρήγορη",
        // About
        ["CREATED BY"] = "ΔΗΜΙΟΥΡΓΟΣ",
        ["PROFESSIONAL"] = "ΕΠΑΓΓΕΛΜΑΤΙΚΑ",
        ["RESEARCH"] = "ΕΡΕΥΝΑ",
        ["EDUCATION"] = "ΕΚΠΑΙΔΕΥΣΗ",
        ["BUILT WITH"] = "ΚΑΤΑΣΚΕΥΗ",
        ["3D MODELS & ART"] = "ΜΟΝΤΕΛΑ & ΓΡΑΦΙΚΑ",
        // Encyclopedia
        ["UNITS"] = "ΜΟΝΑΔΕΣ",
        ["STRUCTURES"] = "ΚΤΙΡΙΑ",
        ["Cost"] = "Κόστος",
        ["Health"] = "Αντοχή",
        ["Armour"] = "Θωράκιση",
        ["Speed"] = "Ταχύτητα",
        ["Range"] = "Βεληνεκές",
        ["Damage"] = "Ζημιά",
        ["Targets"] = "Στόχοι",
        ["Build time"] = "Χρόνος κατασκευής",
        ["Power"] = "Ενέργεια",
        // Loading
        ["LOADING"] = "ΦΟΡΤΩΣΗ",
        ["Preparing the battlefield"] = "Προετοιμασία πεδίου μάχης",
        ["Rebuilding the saved battle"] = "Ανακατασκευή της αποθηκευμένης μάχης",
        // Replays, announcer, veterancy (v0.5)
        ["REPLAY"] = "ΕΠΑΝΑΛΗΨΗ",
        ["REPLAYS"] = "ΕΠΑΝΑΛΗΨΕΙΣ",
        ["Watch your past battles"] = "Δες τις μάχες σου ξανά",
        ["WATCH"] = "ΠΡΟΒΟΛΗ",
        ["WATCH REPLAY"] = "ΔΕΣ ΤΗΝ ΕΠΑΝΑΛΗΨΗ",
        ["WATCH AGAIN"] = "ΞΑΝΑ ΑΠΟ ΤΗΝ ΑΡΧΗ",
        ["RESTART REPLAY"] = "ΕΠΑΝΑΛΗΨΗ ΑΠΟ ΤΗΝ ΑΡΧΗ",
        ["RESTART"] = "ΑΡΧΗ",
        ["EXIT"] = "ΕΞΟΔΟΣ",
        ["MAIN MENU"] = "ΚΥΡΙΟ ΜΕΝΟΥ",
        ["VICTORY"] = "ΝΙΚΗ",
        ["DEFEAT"] = "ΗΤΤΑ",
        ["REPLAY FINISHED"] = "ΤΕΛΟΣ ΕΠΑΝΑΛΗΨΗΣ",
        ["No replays yet. Every battle you finish is recorded here automatically."] = "Δεν υπάρχουν ακόμη επαναλήψεις. Κάθε μάχη που τελειώνεις καταγράφεται εδώ αυτόματα.",
        ["While watching: click the timeline to jump, P to pause, + and − to change speed."] = "Κατά την προβολή: κλικ στη γραμμή χρόνου για μετάβαση, P για παύση, + και − για ταχύτητα.",
        ["Announcer volume"] = "Ένταση εκφωνητή",
        ["Battle announcer"] = "Εκφωνητής μάχης",
        ["Screen shake from explosions"] = "Κούνημα οθόνης από εκρήξεις",
        ["Rookie"] = "Νεοσύλλεκτος",
        ["Veteran"] = "Βετεράνος",
        ["Elite"] = "Επίλεκτος",
        ["Heroic"] = "Ηρωικός",
        // Conditions, garrisons (v0.5.1)
        ["CONDITIONS"] = "ΣΥΝΘΗΚΕΣ",
        ["Day"] = "Μέρα",
        ["Dusk"] = "Σούρουπο",
        ["Night"] = "Νύχτα",
        ["Clear"] = "Αίθριος",
        ["Rain"] = "Βροχή",
        ["Fog"] = "Ομίχλη",
        ["Sandstorm"] = "Αμμοθύελλα",
        ["Snow"] = "Χιόνι",
        ["older version, may play differently"] = "παλαιότερη έκδοση, μπορεί να διαφέρει",
    };
}
