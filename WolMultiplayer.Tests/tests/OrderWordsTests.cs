using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class OrderWordsTests
    {
        // hit-count 2026-12-28_19-17-59: the book was said to greet as the wardrobe does.
        [Test]
        private static void AnAnswerIsToItsOwnOrder()
        {
            var words = new OrderWords();
            string wardrobe = words.Order("greets", "Wardrobe"), again = words.Order("greets", "Wardrobe"), book = words.Order("greets", "Book");
            string answer = OrderWords.Answer(wardrobe.Split('|'), "Bounce Open Close");
            T.Check(OrderWords.Read(answer, wardrobe) == "Bounce Open Close" && OrderWords.Read(answer, again) == "", "to the order it was given to, not to the same words once more");
            T.Check(OrderWords.Read(answer, book) == "", "not to the next one of the same stage");
            T.Check(OrderWords.Read(answer, words.Order("greets", "Wardrobe")) == "", "nor to the same words after another order");
        }

        [Test]
        private static void ArmBeginsAStepEachTime()
        {
            var words = new OrderWords();
            string first = words.Order("arm", "a"), go = words.Order("go"), second = words.Order("arm", "a"), third = words.Order("arm", "a");
            T.Check(first.Split('|')[0] == "1" && go.Split('|')[0] == "1" && second.Split('|')[0] == "2" && third.Split('|')[0] == "3", "steps");
            T.Check(OrderWords.Read(OrderWords.Answer(second.Split('|'), "ready"), third) == "", "an answer to the step before");
            T.Check(go.Split('|').Length == 4 && first.Split('|')[2] == "a", "the places in it");
            T.Check(OrderWords.IsWhole(go) && !OrderWords.IsWhole(go.Substring(0, go.Length - 1)), "whole or not");
        }

        // swing-turn 2026-12-30_08-56-11: the guest cast an arcana eight times and answered about "volley", which the host had not asked for.
        [Test]
        private static void AnAnswerNamesTheStageThatWasAskedFor()
        {
            var words = new OrderWords();
            string before = words.Order("held"), order = words.Order("UseMortalCoil");
            string[] renamed = order.Split('|');
            renamed[1] = "volley";
            T.Check(OrderWords.Read(OrderWords.Answer(renamed, "8;U"), order) == "" && !OrderWords.Knows(order, renamed), "the host reads nothing, and the test says so at once");
            T.Check(OrderWords.Knows(order, order.Split('|')), "the right name");
            T.Check(OrderWords.Knows(order, before.Split('|')) && OrderWords.Knows("", order.Split('|')), "a late answer to the order before is no such fault, nor one before any order");
        }

        [Test]
        private static void HalfAnAnswerIsNone()
        {
            string order = new OrderWords().Order("go"), answer = OrderWords.Answer(order.Split('|'), "ready");
            for (int length = 0; length < answer.Length; length++)
                T.Check(OrderWords.Read(answer.Substring(0, length), order) == "", $"the first {length}");
            T.Check(OrderWords.Read(answer, "") == "", "before any order");
        }

        // O719: asked in every frame, so nothing is built to compare with. As the comparison with a built answer says it.
        [Test]
        private static void SaysIsAsComparingWithTheAnswer()
        {
            var words = new OrderWords();
            string[] orders = { words.Order("arm", "a", "b"), words.Order("go", ""), words.Order("go", "x"), words.Order("g") };
            string[] whats = { "", "ready", "read", "readyy", "end", "4end" };
            var answers = new System.Collections.Generic.List<string> { "", "|", "4end", "4end|g", "4end|g||", "4end|g||en", "4end|g||end|" };
            foreach (string order in orders) foreach (string what in whats) answers.Add(OrderWords.Answer(order.Split('|'), what));
            int yes = 0;
            foreach (string answer in answers)
                foreach (string order in orders)
                {
                    foreach (string what in whats)
                    {
                        bool says = OrderWords.Says(answer, order.Split('|'), what);
                        if (says) yes++;
                        T.Check(says == (answer == OrderWords.Answer(order.Split('|'), what)), $"'{answer}' to {order} in '{what}'");
                    }
                    T.Check(new OrderWords.LastRead().Of(answer, order) == OrderWords.Read(answer, order), "the words of it");
                }
            T.Check(yes == orders.Length * whats.Length, "each its own only");
        }

        [Test]
        private static void KeptPartsAndWordsFollowTheText()
        {
            var words = new OrderWords();
            var parts = new OrderWords.Parts();
            var said = new OrderWords.LastRead();
            string first = words.Order("arm", "a"), second = words.Order("arm", "a");
            string one = OrderWords.Answer(first.Split('|'), "one"), two = OrderWords.Answer(second.Split('|'), "two");
            T.Check(string.Join("|", parts.Of(first)) == first && ReferenceEquals(parts.Of(first), parts.Of(first)), "split once");
            T.Check(string.Join("|", parts.Of(second)) == second && string.Join("|", parts.Of(first)) == first, "another text, and back");
            T.Check(parts.Of("").Length == 1 && said.Of("", first) == "", "nothing yet");
            T.Check(said.Of(one, first) == "one" && said.Of(one, second) == "" && said.Of(two, second) == "two" && said.Of(two, first) == "", "either of the two may be new");
        }
    }
}
