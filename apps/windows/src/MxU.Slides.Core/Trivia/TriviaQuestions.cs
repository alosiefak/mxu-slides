using MxU.Slides.Core.Scripture;

namespace MxU.Slides.Core.Trivia;

/// <param name="Choices">Two to four, in the order they are shown.</param>
/// <param name="Right">Which choice is right.</param>
/// <param name="Reference">Where the answer is, or empty.</param>
/// <param name="Verse">The words shown with the answer (KJV), or empty.</param>
public sealed record TriviaQuestion(string Question, IReadOnlyList<string> Choices, int Right, string Reference, string Verse);

/// <summary>
/// The questions the app comes with, and reading a church's own. The built-in ones are simple on
/// purpose, and a test checks every verse against the King James text built into the app.
/// </summary>
public static class TriviaQuestions
{
    public static IReadOnlyList<TriviaQuestion> BuiltIn { get; } = Build();

    /// <summary>The questions for one run: the church's own first, then the built-in ones from where the last run stopped.</summary>
    public static IReadOnlyList<TriviaQuestion> Pick(IReadOnlyList<TriviaQuestion> own, int from, int count)
    {
        var picked = own.Take(count).ToList();
        for (var i = 0; picked.Count < count; i++) picked.Add(BuiltIn[(int)(((long)from + i) % BuiltIn.Count + BuiltIn.Count) % BuiltIn.Count]);
        return picked;
    }

    /// <summary>
    /// A church's own questions from plain text. Blocks are separated by an empty line: the question,
    /// its answers one to a line with a * before the right one, and (if wanted) a Bible reference last.
    /// Blocks that don't make a question are reported, never shown.
    /// </summary>
    public static (IReadOnlyList<TriviaQuestion> Questions, IReadOnlyList<string> Problems) Read(string? text, Func<string, string?>? verse = null)
    {
        var questions = new List<TriviaQuestion>();
        var problems = new List<string>();
        foreach (var block in (text ?? "").ReplaceLineEndings("\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            var lines = block.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            if (lines.Count == 0) continue;
            var reference = "";
            if (lines.Count > 3 && !lines[^1].StartsWith('*') && PassageReference.Parse(lines[^1]) is not null)
            {
                reference = lines[^1];
                lines.RemoveAt(lines.Count - 1);
            }
            var answers = lines.Skip(1).ToList();
            var right = answers.FindIndex(a => a.StartsWith('*'));
            if (answers.Count is < 2 or > 4) problems.Add($"“{lines[0]}” needs two to four answers.");
            else if (right < 0 || answers.Count(a => a.StartsWith('*')) != 1) problems.Add($"“{lines[0]}” needs one * before the right answer.");
            else questions.Add(new TriviaQuestion(lines[0], [.. answers.Select(a => a.TrimStart('*').Trim())], right, reference,
                reference.Length > 0 ? Shortened(verse?.Invoke(reference) ?? "") : ""));
        }
        return (questions, problems);
    }

    /// <summary>A long passage cut at a word, so it stays big enough to read.</summary>
    private static string Shortened(string words, int most = 170)
    {
        words = string.Join(' ', words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (words.Length <= most) return words;
        return words[..words.LastIndexOf(' ', most)].TrimEnd(',', ';', ':', '.') + "…";
    }

    private static List<TriviaQuestion> Build()
    {
        var list = new List<TriviaQuestion>();
        void Q(string question, string right, string b, string c, string d, string reference, string verse)
        {
            // The right answer's place moves from question to question, always the same way.
            var place = (list.Count * 7 + list.Count / 4 * 3 + 1) % 4;
            var choices = new List<string> { b, c, d };
            choices.Insert(place, right);
            list.Add(new TriviaQuestion(question, choices, place, reference, verse));
        }
        Q("Who built the ark?", "Noah", "Moses", "Abraham", "David", "Genesis 6:22", "Thus did Noah; according to all that God commanded him, so did he.");
        Q("In which town was Jesus born?", "Bethlehem", "Nazareth", "Jerusalem", "Jericho", "Matthew 2:1", "Now when Jesus was born in Bethlehem of Judaea in the days of Herod the king");
        Q("How many disciples did Jesus choose as apostles?", "Twelve", "Seven", "Ten", "Forty", "Luke 6:13", "he called unto him his disciples: and of them he chose twelve, whom also he named apostles");
        Q("What did David use to defeat Goliath?", "A sling and a stone", "A sword", "A spear", "A bow", "1 Samuel 17:50", "So David prevailed over the Philistine with a sling and with a stone");
        Q("What did God create first?", "Light", "The sea", "Animals", "The stars", "Genesis 1:3", "And God said, Let there be light: and there was light.");
        Q("What was Joseph's special gift from his father?", "A coat of many colours", "A gold ring", "A white horse", "A silver cup", "Genesis 37:3", "and he made him a coat of many colours.");
        Q("Who was swallowed by a great fish?", "Jonah", "Peter", "Elijah", "Job", "Jonah 1:17", "Now the LORD had prepared a great fish to swallow up Jonah.");
        Q("Where was Daniel put for praying to God?", "A den of lions", "A deep well", "A ship", "A tower", "Daniel 6:16", "they brought Daniel, and cast him into the den of lions");
        Q("What was the first miracle of Jesus?", "Turning water into wine", "Walking on water", "Feeding a crowd", "Healing a blind man", "John 2:11", "This beginning of miracles did Jesus in Cana of Galilee, and manifested forth his glory");
        Q("How many days and nights was Jesus in the wilderness?", "Forty", "Three", "Seven", "Twelve", "Matthew 4:2", "And when he had fasted forty days and forty nights, he was afterward an hungred.");
        Q("What did Moses stretch his hand over, so Israel could cross?", "The sea", "The desert", "The mountain", "The city wall", "Exodus 14:21", "And Moses stretched out his hand over the sea");
        Q("Who baptised Jesus?", "John the Baptist", "Peter", "Andrew", "Nicodemus", "Matthew 3:13", "Then cometh Jesus from Galilee to Jordan unto John, to be baptized of him.");
        Q("Which city's walls fell down flat?", "Jericho", "Babylon", "Nineveh", "Damascus", "Joshua 6:20", "the people shouted with a great shout, that the wall fell down flat");
        Q("Finish the verse: “The LORD is my…”", "Shepherd", "Teacher", "Neighbour", "Father", "Psalm 23:1", "The LORD is my shepherd; I shall not want.");
        Q("How many loaves fed the five thousand?", "Five", "Two", "Seven", "Twelve", "Matthew 14:17", "And they say unto him, We have here but five loaves, and two fishes.");
        Q("Who climbed a tree to see Jesus?", "Zacchaeus", "Matthew", "Lazarus", "Thomas", "Luke 19:4", "And he ran before, and climbed up into a sycomore tree to see him");
        Q("What is the first book of the Bible?", "Genesis", "Exodus", "Matthew", "Psalms", "Genesis 1:1", "In the beginning God created the heaven and the earth.");
        Q("What was the name of Jesus' mother?", "Mary", "Martha", "Elisabeth", "Anna", "Luke 1:30", "And the angel said unto her, Fear not, Mary: for thou hast found favour with God.");
        Q("Which disciple walked on the water to Jesus?", "Peter", "John", "James", "Philip", "Matthew 14:29", "And when Peter was come down out of the ship, he walked on the water, to go to Jesus.");
        Q("Whom did Jesus call out of the tomb after four days?", "Lazarus", "Stephen", "Jairus", "Bartimaeus", "John 11:43", "he cried with a loud voice, Lazarus, come forth.");
        Q("What did Solomon ask God for?", "An understanding heart", "Long life", "Great riches", "A strong army", "1 Kings 3:9", "Give therefore thy servant an understanding heart to judge thy people");
        Q("What sign did God set in the cloud after the flood?", "A rainbow", "A star", "A dove", "A pillar of fire", "Genesis 9:13", "I do set my bow in the cloud, and it shall be for a token of a covenant");
        Q("What did the wise men follow?", "A star", "A shepherd", "A river", "A map", "Matthew 2:2", "for we have seen his star in the east, and are come to worship him");
        Q("How did God speak to Moses at Horeb?", "From a burning bush", "In a dream", "Through a prophet", "From a boat", "Exodus 3:2", "behold, the bush burned with fire, and the bush was not consumed");
        Q("Which of these is a fruit of the Spirit?", "Joy", "Wealth", "Power", "Fame", "Galatians 5:22", "But the fruit of the Spirit is love, joy, peace, longsuffering, gentleness, goodness, faith");
        Q("Who wrote most of the letters in the New Testament?", "Paul", "Peter", "Luke", "Timothy", "Romans 1:1", "Paul, a servant of Jesus Christ, called to be an apostle, separated unto the gospel of God");
        Q("What was Matthew's work before he followed Jesus?", "Collecting taxes", "Fishing", "Building", "Farming", "Matthew 9:9", "he saw a man, named Matthew, sitting at the receipt of custom");
        Q("What was found when the women came to the tomb?", "The stone rolled away", "A locked gate", "A sleeping gardener", "A burning lamp", "Luke 24:2", "And they found the stone rolled away from the sepulchre.");
        Q("How many smooth stones did David take from the brook?", "Five", "One", "Seven", "Twelve", "1 Samuel 17:40", "and chose him five smooth stones out of the brook");
        Q("What did Esau sell for a meal?", "His birthright", "His bow", "His tent", "His field", "Genesis 25:33", "and he sold his birthright unto Jacob");
        Q("Who stayed with Naomi and would not leave her?", "Ruth", "Orpah", "Esther", "Hannah", "Ruth 1:16", "whither thou goest, I will go; and where thou lodgest, I will lodge");
        Q("Which queen risked her life to save her people?", "Esther", "Sheba", "Jezebel", "Vashti", "Esther 4:14", "who knoweth whether thou art come to the kingdom for such a time as this?");
        Q("Who was the strong man whose hair was his secret?", "Samson", "Saul", "Gideon", "Joshua", "Judges 16:17", "if I be shaven, then my strength will go from me");
        Q("What came down from heaven to feed Israel?", "Manna", "Figs", "Honey", "Olives", "Exodus 16:31", "And the house of Israel called the name thereof Manna");
        Q("How long was Jonah inside the fish?", "Three days and nights", "One day", "Seven days", "Forty days", "Jonah 1:17", "And Jonah was in the belly of the fish three days and three nights.");
        Q("Who asked God for a sign with a fleece of wool?", "Gideon", "Samuel", "Caleb", "Aaron", "Judges 6:37", "Behold, I will put a fleece of wool in the floor");
        Q("What did the prodigal son's father do when he saw him?", "Ran to him", "Hid from him", "Sent him away", "Called a judge", "Luke 15:20", "his father saw him, and had compassion, and ran, and fell on his neck, and kissed him");
        Q("Which is the shortest verse in the KJV Bible?", "Jesus wept.", "God is love.", "Pray always.", "Rejoice evermore.", "John 11:35", "Jesus wept.");
        Q("What did Jesus ride into Jerusalem?", "A young ass", "A white horse", "A camel", "A chariot", "John 12:14", "And Jesus, when he had found a young ass, sat thereon");
        Q("Who was Abraham's promised son?", "Isaac", "Ishmael", "Jacob", "Lot", "Genesis 21:3", "And Abraham called the name of his son that was born unto him, whom Sarah bare to him, Isaac.");
        return list;
    }
}
