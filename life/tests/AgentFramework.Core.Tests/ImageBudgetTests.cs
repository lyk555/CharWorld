using System.Collections.Generic;
using System.Linq;
using AgentFramework.Model;
using NUnit.Framework;

namespace AgentFramework.Core.Tests
{
    /// <summary>The picture budget (ImageBudgets.Fit).</summary>
    public class ImageBudgetTests
    {
        static AgentMessage Observation(string call, int bytes)
        {
            var m = new AgentMessage { Role = MessageRole.User, ObservedToolCallId = call };
            m.ContentParts.Add(ContentPart.MakeText("Generated observation from tool call " + call));
            var part = ContentPart.MakeImageBytes(new byte[bytes], "image/jpeg");
            part.IsObservation = true;
            m.ContentParts.Add(part);
            return m;
        }

        static int Images(IEnumerable<AgentMessage> conversation) => conversation.Sum(m => m.ContentParts.Count(p => p.Type != ContentPartType.Text));

        static bool HasImage(AgentMessage m) => m.ContentParts.Any(p => p.Type != ContentPartType.Text);

        [Test]
        public void WithinTheBudgetNothingChanges()
        {
            var conversation = Enumerable.Range(0, 4).Select(i => Observation("c" + i, 100)).ToList();
            Assert.That(ImageBudgets.Fit(conversation, 3, new ImageBudget { MaxImagesPerRequest = 4 }), Is.False);
            Assert.That(Images(conversation), Is.EqualTo(4));
        }

        [Test]
        public void OverTheCountTheNewestEarlierStayWithinHalfAndTheNewBatchStays()
        {
            // Ten earlier pictures, then a batch of two: budget 8, so the batch and the newest earlier ones within half (4) stay.
            var conversation = Enumerable.Range(0, 10).Select(i => Observation("old" + i, 100)).ToList();
            int batch = conversation.Count;
            conversation.Add(Observation("new0", 100));
            conversation.Add(Observation("new1", 100));
            Assert.That(ImageBudgets.Fit(conversation, batch, new ImageBudget { MaxImagesPerRequest = 8 }), Is.True);
            Assert.That(HasImage(conversation[batch]) && HasImage(conversation[batch + 1]), Is.True, "the new batch stays");
            Assert.That(Images(conversation), Is.EqualTo(4), "two new and two earlier: four, half the budget");
            Assert.That(HasImage(conversation[9]) && HasImage(conversation[8]), Is.True, "the newest earlier ones stay");
            Assert.That(HasImage(conversation[7]), Is.False);
            Assert.That(conversation[0].ContentParts[1].Text, Does.Contain("retired"));
            Assert.That(conversation[0].ContentParts[1].Text, Does.Contain("old0"));
        }

        [Test]
        public void TheBytesCountToo()
        {
            var conversation = Enumerable.Range(0, 5).Select(i => Observation("c" + i, 1000)).ToList();
            int batch = 4;
            Assert.That(ImageBudgets.Fit(conversation, batch, new ImageBudget { MaxImagesPerRequest = 0, MaxInlineBytes = 4000 }), Is.True);
            // The new one stays (1000), earlier ones fill up to half the bytes (2000): one more.
            Assert.That(Images(conversation), Is.EqualTo(2));
        }

        [Test]
        public void TheUsersOwnPicturesAlwaysStay()
        {
            var reference = new AgentMessage { Role = MessageRole.User };
            reference.ContentParts.Add(ContentPart.MakeImageBytes(new byte[100], "image/png"));
            var conversation = new List<AgentMessage> { reference };
            conversation.AddRange(Enumerable.Range(0, 6).Select(i => Observation("c" + i, 100)));
            Assert.That(ImageBudgets.Fit(conversation, 6, new ImageBudget { MaxImagesPerRequest = 4 }), Is.True);
            Assert.That(HasImage(conversation[0]), Is.True);
            Assert.That(HasImage(conversation[6]), Is.True);
        }

        [Test]
        public void ANewBatchBeyondTheWholeBudgetIsNotAttached()
        {
            var conversation = Enumerable.Range(0, 5).Select(i => Observation("c" + i, 100)).ToList();
            Assert.That(ImageBudgets.Fit(conversation, 0, new ImageBudget { MaxImagesPerRequest = 3 }), Is.True);
            Assert.That(Images(conversation), Is.EqualTo(3));
            Assert.That(conversation[4].ContentParts[1].Text, Does.StartWith("UNREAD OBSERVATION"));
        }
    }
}
