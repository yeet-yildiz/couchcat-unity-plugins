using System;
using System.Buffers;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using CouchCat.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CouchCat.Net.Tests
{
    public class LocalMessagingTests
    {
        private LocalWorld world;
        private List<string> log;

        [SetUp]
        public void SetUp()
        {
            world = new LocalWorld(localPlayerCount: 2);
            log = new List<string>();
        }

        [TearDown]
        public void TearDown() => world.Dispose();

        private void OnPingIntent(IGamePlayer from, in Ping intent) => log.Add($"intent {intent.Value} from {from.Id.Value}");
        private void OnPingMessage(in Ping message, IGamePlayer target) => log.Add($"message {message.Value} to {(target == null ? "all" : target.Id.Value.ToString())}");
        private void OnOtherMessage(in Other message, IGamePlayer target) => log.Add($"other {message.Value}");

        // ---- Timing and order ----

        [Test]
        public void Handlers_NeverRunInsideSend()
        {
            world.Messaging.Register<Ping>(OnPingIntent);
            world.Messaging.Subscribe<Ping>(OnPingMessage);

            world.Messaging.Send(world.Player(1), new Ping(1));
            world.Messaging.SendToAll(new Ping(2));
            CollectionAssert.IsEmpty(log);
            Assert.AreEqual(2, world.Messaging.QueuedCount);

            world.Messaging.Dispatch();
            CollectionAssert.AreEqual(new[] { "intent 1 from 1", "message 2 to all" }, log);
        }

        [Test]
        public void Delivery_IsInSendOrder_AcrossTypes()
        {
            world.Messaging.Subscribe<Ping>(OnPingMessage);
            world.Messaging.Subscribe<Other>(OnOtherMessage);

            world.Messaging.SendToAll(new Ping(1));
            world.Messaging.SendToAll(new Other(2));
            world.Messaging.SendToAll(new Ping(3));
            world.Messaging.Dispatch();

            CollectionAssert.AreEqual(new[] { "message 1 to all", "other 2", "message 3 to all" }, log);
        }

        [Test]
        public void SendsFromHandlers_WaitForTheNextDispatch()
        {
            MessageHandler<Ping> resend = null;
            resend = (in Ping m, IGamePlayer _) =>
            {
                log.Add($"got {m.Value}");
                world.Messaging.SendToAll(new Ping(m.Value + 1));
            };
            world.Messaging.Subscribe(resend);

            world.Messaging.SendToAll(new Ping(1));
            world.Messaging.Dispatch();
            CollectionAssert.AreEqual(new[] { "got 1" }, log);

            world.Messaging.Dispatch();
            CollectionAssert.AreEqual(new[] { "got 1", "got 2" }, log);
        }

        [Test]
        public void LeavingTheSession_DropsEverythingQueued()
        {
            world.Messaging.Subscribe<Ping>(OnPingMessage);
            world.Messaging.SendToAll(new Ping(1));

            world.Session.Leave();
            world.Session.StartLocal();
            world.Messaging.Dispatch();

            CollectionAssert.IsEmpty(log);
            Assert.AreEqual(0, world.Messaging.QueuedCount);
        }

        [Test]
        public void LeavingFromAHandler_StopsTheDispatch()
        {
            MessageHandler<Ping> leave = (in Ping m, IGamePlayer _) =>
            {
                log.Add($"got {m.Value}");
                world.Session.Leave();
            };
            world.Messaging.Subscribe(leave);
            world.Messaging.SendToAll(new Ping(1));
            world.Messaging.SendToAll(new Ping(2));

            world.Messaging.Dispatch();

            CollectionAssert.AreEqual(new[] { "got 1" }, log);
        }

        [Test]
        public void ANewSessionStartedByAHandler_GetsItsMessagesInTheNextDispatch()
        {
            MessageHandler<Ping> restart = (in Ping m, IGamePlayer _) =>
            {
                log.Add($"got {m.Value}");
                if (m.Value != 1) return;
                world.Session.Leave();
                world.Session.StartLocal();
                world.Messaging.SendToAll(new Ping(3));
            };
            world.Messaging.Subscribe(restart);
            world.Messaging.SendToAll(new Ping(1));
            world.Messaging.SendToAll(new Ping(2)); // the old session's: dropped

            world.Messaging.Dispatch();
            CollectionAssert.AreEqual(new[] { "got 1" }, log);

            world.Messaging.Dispatch();
            CollectionAssert.AreEqual(new[] { "got 1", "got 3" }, log);
        }

        [Test]
        public void DispatchFromAHandler_IsIgnoredWithAWarning_AndTheOuterDispatchFinishes()
        {
            MessageHandler<Ping> flush = (in Ping m, IGamePlayer _) =>
            {
                log.Add($"got {m.Value}");
                world.Messaging.Dispatch();
            };
            world.Messaging.Subscribe(flush);
            world.Messaging.SendToAll(new Ping(1));
            world.Messaging.SendToAll(new Ping(2));

            LogAssert.Expect(LogType.Warning, new Regex("Dispatch was called from a handler"));
            LogAssert.Expect(LogType.Warning, new Regex("Dispatch was called from a handler"));
            world.Messaging.Dispatch();

            CollectionAssert.AreEqual(new[] { "got 1", "got 2" }, log);
            Assert.AreEqual(0, world.Messaging.QueuedCount);
        }

        [Test]
        public void AStoppedHandlerThatStartsANewSession_KeepsWhatTheNewSessionSends()
        {
            world.Messaging.Subscribe<Ping>(OnPingMessage);
            world.Messaging.SendToAll(new Ping(1));
            System.Action playAgain = null;
            playAgain = () =>
            {
                world.Session.Stopped -= playAgain;
                world.Session.StartLocal();
                world.Messaging.SendToAll(new Ping(2));
            };
            world.Session.Stopped += playAgain;

            world.Session.Leave();
            world.Messaging.Dispatch();

            CollectionAssert.AreEqual(new[] { "message 2 to all" }, log);
        }

        [Test]
        public void AThrowingStoppedHandler_DoesNotKeepTheQueue()
        {
            world.Session.Stopped += () => throw new InvalidOperationException("stopped failed");
            world.Messaging.Subscribe<Ping>(OnPingMessage);
            world.Messaging.SendToAll(new Ping(1));

            LogAssert.Expect(LogType.Exception, new Regex("stopped failed"));
            world.Session.Leave();

            Assert.AreEqual(0, world.Messaging.QueuedCount);
        }

        // ---- Intents ----

        [Test]
        public void Intent_FromARemovedPlayer_IsDropped()
        {
            world.Messaging.Register<Ping>(OnPingIntent);
            world.Messaging.Send(world.Player(1), new Ping(1));
            world.Messaging.Send(world.Player(2), new Ping(2));

            world.RemovePlayer(1);
            world.Messaging.Dispatch();

            CollectionAssert.AreEqual(new[] { "intent 2 from 2" }, log);
        }

        [Test]
        public void Intent_FromAPlayerWhoIsNotLocal_IsRefused()
        {
            var remote = new FakePlayer(9);
            world.Players.TryAdd(remote);
            world.Messaging.Register<Ping>(OnPingIntent);

            LogAssert.Expect(LogType.Error, new Regex("sender isn't a local player"));
            world.Messaging.Send(remote, new Ping(1));
            LogAssert.Expect(LogType.Error, new Regex("sender isn't a local player"));
            world.Messaging.Send(null, new Ping(1));

            Assert.AreEqual(0, world.Messaging.QueuedCount);
        }

        [Test]
        public void Intent_WithoutASession_IsRefused()
        {
            world.Session.Leave();
            LogAssert.Expect(LogType.Error, new Regex("no session is running"));
            world.Messaging.Send(world.Player(1), new Ping(1));
            Assert.AreEqual(0, world.Messaging.QueuedCount);
        }

        [Test]
        public void Intent_WithoutAHandler_IsDroppedWithAWarning()
        {
            world.Messaging.Send(world.Player(1), new Ping(1));
            LogAssert.Expect(LogType.Warning, new Regex("Ping has no handler"));
            world.Messaging.Dispatch();
        }

        [Test]
        public void Register_ASecondHandler_Throws()
        {
            world.Messaging.Register<Ping>(OnPingIntent);
            Assert.Throws<InvalidOperationException>(() => world.Messaging.Register<Ping>((IGamePlayer _, in Ping __) => { }));
        }

        [Test]
        public void Unregister_OnlyRemovesTheRegisteredHandler()
        {
            world.Messaging.Register<Ping>(OnPingIntent);
            Assert.IsFalse(world.Messaging.Unregister<Ping>((IGamePlayer _, in Ping __) => { }));
            Assert.IsFalse(world.Messaging.Unregister<Other>((IGamePlayer _, in Other __) => { }));
            Assert.IsTrue(world.Messaging.Unregister<Ping>(OnPingIntent));

            world.Messaging.Register<Ping>(OnPingIntent); // free again
        }

        [Test]
        public void HandlerException_IsLogged_AndDeliveryContinues()
        {
            world.Messaging.Register<Ping>((IGamePlayer _, in Ping __) => throw new InvalidOperationException("boom"));
            world.Messaging.Subscribe<Ping>(OnPingMessage);
            world.Messaging.Send(world.Player(1), new Ping(1));
            world.Messaging.SendToAll(new Ping(2));

            LogAssert.Expect(LogType.Exception, new Regex("boom"));
            world.Messaging.Dispatch();

            CollectionAssert.AreEqual(new[] { "message 2 to all" }, log);
        }

        // ---- Messages ----

        [Test]
        public void SendTo_PassesTheTarget_AndSendToAllPassesNull()
        {
            world.Messaging.Subscribe<Ping>(OnPingMessage);
            world.Messaging.SendTo(world.Player(2), new Ping(1));
            world.Messaging.SendToAll(new Ping(2));
            world.Messaging.Dispatch();

            CollectionAssert.AreEqual(new[] { "message 1 to 2", "message 2 to all" }, log);
        }

        [Test]
        public void SendTo_ATargetRemovedBeforeDelivery_IsDropped()
        {
            world.Messaging.Subscribe<Ping>(OnPingMessage);
            world.Messaging.SendTo(world.Player(2), new Ping(1));
            world.RemovePlayer(2);
            world.Messaging.Dispatch();

            CollectionAssert.IsEmpty(log);
        }

        [Test]
        public void SendTo_APlayerWithNoLocalPlayerHere_IsDropped()
        {
            var bot = new FakePlayer(9);
            world.Players.TryAdd(bot);
            world.Messaging.Subscribe<Ping>(OnPingMessage);

            world.Messaging.SendTo(bot, new Ping(1));
            world.Messaging.Dispatch();

            CollectionAssert.IsEmpty(log);
        }

        [Test]
        public void SendTo_AnUnregisteredPlayer_IsRefused()
        {
            LogAssert.Expect(LogType.Error, new Regex("target isn't a registered player"));
            world.Messaging.SendTo(new FakePlayer(1), new Ping(1)); // same id as player 1, other instance
            Assert.AreEqual(0, world.Messaging.QueuedCount);
        }

        [Test]
        public void SendToAllExcept_ALocalPlayer_DeliversNothing_SinceThisIsTheOnlyMachine()
        {
            var bot = new FakePlayer(9);
            world.Players.TryAdd(bot);
            world.Messaging.Subscribe<Ping>(OnPingMessage);

            world.Messaging.SendToAllExcept(world.Player(1), new Ping(1));
            world.Messaging.SendToAllExcept(bot, new Ping(2));
            world.Messaging.Dispatch();

            CollectionAssert.AreEqual(new[] { "message 2 to all" }, log);
        }

        [Test]
        public void Messages_AreAuthorityOnly()
        {
            world.Session.Leave();
            LogAssert.Expect(LogType.Error, new Regex("only the authority"));
            world.Messaging.SendToAll(new Ping(1));
            LogAssert.Expect(LogType.Error, new Regex("only the authority"));
            world.Messaging.SendTo(world.Player(1), new Ping(1));
            LogAssert.Expect(LogType.Error, new Regex("only the authority"));
            world.Messaging.SendToAllExcept(world.Player(1), new Ping(1));
            Assert.AreEqual(0, world.Messaging.QueuedCount);
        }

        [Test]
        public void SeveralSubscribers_AllRun_AndUnsubscribeRemovesOne()
        {
            world.Messaging.Subscribe<Ping>(OnPingMessage);
            world.Messaging.Subscribe<Ping>(OnPingMessage);
            Assert.IsTrue(world.Messaging.Unsubscribe<Ping>(OnPingMessage));
            Assert.IsFalse(world.Messaging.Unsubscribe<Other>(OnOtherMessage));

            world.Messaging.SendToAll(new Ping(1));
            world.Messaging.Dispatch();

            CollectionAssert.AreEqual(new[] { "message 1 to all" }, log);
        }

        [Test]
        public void SubscribingDuringDelivery_TakesEffectForTheNextMessage()
        {
            MessageHandler<Ping> subscribeMore = null;
            subscribeMore = (in Ping m, IGamePlayer _) =>
            {
                log.Add($"first {m.Value}");
                world.Messaging.Unsubscribe(subscribeMore);
                world.Messaging.Subscribe<Ping>(OnPingMessage);
            };
            world.Messaging.Subscribe(subscribeMore);
            world.Messaging.SendToAll(new Ping(1));
            world.Messaging.SendToAll(new Ping(2));

            world.Messaging.Dispatch();

            CollectionAssert.AreEqual(new[] { "first 1", "message 2 to all" }, log);
        }

        // ---- Serialization round-trip ----

        [Test]
        public void RoundTrip_HandlersGetTheDeserializedCopy()
        {
            int notSent = -1;
            world.Messaging.Subscribe((in WithLocalOnlyField m, IGamePlayer _) => notSent = m.NotSent);

            world.Messaging.SendToAll(new WithLocalOnlyField { Sent = 1, NotSent = 2 });
            world.Messaging.Dispatch();

            Assert.AreEqual(0, notSent, "a field Serialize skips doesn't arrive, as online");
        }

        [Test]
        public void RoundTrip_RefusesNonFiniteValues()
        {
            world.Messaging.Register<Position>((IGamePlayer _, in Position __) => log.Add("intent"));

            LogAssert.Expect(LogType.Error, new Regex(@"Didn't send message .*Position: WriteVector3 got .*NaN"));
            world.Messaging.SendToAll(new Position { Value = new Vector3(float.NaN, 0, 0) });
            LogAssert.Expect(LogType.Error, new Regex(@"Didn't send intent .*Position"));
            world.Messaging.Send(world.Player(1), new Position { Value = Vector3.positiveInfinity });

            Assert.AreEqual(0, world.Messaging.QueuedCount);
        }

        [Test]
        public void RoundTrip_CatchesADeserializeThatDoesNotMatchSerialize()
        {
            LogAssert.Expect(LogType.Error, new Regex(@"Mismatched: Deserialize doesn't read back.*bytes were written but not read"));
            world.Messaging.SendToAll(new Mismatched { Value = 1 });
            LogAssert.Expect(LogType.Error, new Regex(@"ReadsTooMuch: Deserialize doesn't read back.*ended early"));
            world.Messaging.SendToAll(new ReadsTooMuch { A = 1 });

            Assert.AreEqual(0, world.Messaging.QueuedCount);
        }

        [Test]
        public void RoundTrip_CatchesNonFiniteValues_EvenWhenNobodyWouldReceiveTheMessage()
        {
            LogAssert.Expect(LogType.Error, new Regex("Position"));
            world.Messaging.SendToAllExcept(world.Player(1), new Position { Value = new Vector3(float.NaN, 0, 0) });
        }

        [Test]
        public void RoundTrip_RefusesAStringThatIsNotValidUtf16()
        {
            var cut = "cat 😺".Substring(0, 5); // ends in the first half of the emoji's surrogate pair

            LogAssert.Expect(LogType.Error, new Regex(@"Didn't send message .*Named: WriteString got a string that isn't valid UTF-16"));
            Assert.DoesNotThrow(() => world.Messaging.SendToAll(new Named { Name = cut }));

            Assert.AreEqual(0, world.Messaging.QueuedCount);
        }

        [Test]
        public void RoundTrip_LogsOtherSerializeExceptions_InsteadOfThrowing()
        {
            LogAssert.Expect(LogType.Error, new Regex(@"Didn't send intent .*WithArray: Serialize threw NullReferenceException"));
            Assert.DoesNotThrow(() => world.Messaging.Send(world.Player(1), new WithArray()));

            Assert.AreEqual(0, world.Messaging.QueuedCount);
        }

        [Test]
        public void WithoutRoundTrip_TheStructIsPassedAsIs()
        {
            world.Messaging.RoundTrip = false;
            Vector3 received = default;
            world.Messaging.Subscribe((in Position m, IGamePlayer _) => received = m.Value);

            world.Messaging.SendToAll(new Position { Value = new Vector3(float.NaN, 0, 0) });
            world.Messaging.Dispatch();

            Assert.IsTrue(float.IsNaN(received.x));
        }

        [Test]
        public void RoundTrip_IsOnInTheEditor()
        {
            Assert.IsTrue(world.Messaging.RoundTrip);
        }

        /// <summary>Notes the memory it is written to and read from.</summary>
        private struct Spy : IMessage, INetSerializable
        {
            public static byte[] Written, Read;
            public void Serialize(INetWriter writer)
            {
                writer.WriteInt(1);
                Written = ((PooledByteBuffer)writer).Written.Array;
            }
            public void Deserialize(INetReader reader)
            {
                reader.ReadInt();
                Read = ((PooledByteBuffer)reader).Written.Array;
            }
        }

        [Test]
        public void Dispose_GivesTheBuffersBackToThePool()
        {
            world.Messaging.SendToAll(new Spy());
            Assert.AreNotSame(Spy.Written, Spy.Read);

            world.Messaging.Dispose();

            var first = ArrayPool<byte>.Shared.Rent(Spy.Read.Length); // the pool hands out the last ones returned
            var second = ArrayPool<byte>.Shared.Rent(Spy.Written.Length);
            ArrayPool<byte>.Shared.Return(second);
            ArrayPool<byte>.Shared.Return(first);
            Assert.AreSame(Spy.Read, first);
            Assert.AreSame(Spy.Written, second);
        }
    }
}
