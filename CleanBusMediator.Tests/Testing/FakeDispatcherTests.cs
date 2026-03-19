using CleanBusMediator.Core;
using CleanBusMediator.Tests.Helpers;
using CleanBusMediator.Testing;
using FluentAssertions;

namespace CleanBusMediator.Tests.Testing;

public class FakeDispatcherTests
{
    // ─────────────────────────────────────────────
    //  Setup — sync value
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Setup_ValueOverload_ReturnsPreconfiguredValue()
    {
        var fake = new FakeDispatcher()
            .Setup<EchoCommand, string>("preset-value");

        var result = await fake.Send(new EchoCommand("ignored"));

        result.Should().Be("preset-value");
    }

    // ─────────────────────────────────────────────
    //  Setup — sync factory
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Setup_SyncFactory_ReceivesCommand()
    {
        var fake = new FakeDispatcher()
            .Setup<EchoCommand, string>(cmd => $"echo:{cmd.Text}");

        var result = await fake.Send(new EchoCommand("world"));

        result.Should().Be("echo:world");
    }

    // ─────────────────────────────────────────────
    //  Setup — async factory
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Setup_AsyncFactory_WorksCorrectly()
    {
        var fake = new FakeDispatcher()
            .Setup<AddCommand, int>(async (cmd, ct) =>
            {
                await Task.Yield();
                return cmd.A + cmd.B;
            });

        var result = await fake.Send(new AddCommand(4, 6));

        result.Should().Be(10);
    }

    // ─────────────────────────────────────────────
    //  SetupThrows
    // ─────────────────────────────────────────────

    [Fact]
    public async Task SetupThrows_WhenCommandSent_ThrowsConfiguredException()
    {
        var fake = new FakeDispatcher()
            .SetupThrows<EchoCommand>(new InvalidOperationException("injected error"));

        var act = () => fake.Send(new EchoCommand("x"));

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("injected error");
    }

    // ─────────────────────────────────────────────
    //  No setup — throws helpful error
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Send_NoSetup_ThrowsInvalidOperationWithHelpfulMessage()
    {
        var fake = new FakeDispatcher();

        var act = () => fake.Send(new EchoCommand("x"));

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*No setup found*");
    }

    // ─────────────────────────────────────────────
    //  WasSent / SendCount / LastSent / AllSent
    // ─────────────────────────────────────────────

    [Fact]
    public async Task WasSent_AfterSend_ReturnsTrue()
    {
        var fake = new FakeDispatcher().Setup<EchoCommand, string>("ok");

        await fake.Send(new EchoCommand("a"));

        fake.WasSent<EchoCommand>().Should().BeTrue();
    }

    [Fact]
    public async Task SendCount_MultipleSends_ReturnsCorrectCount()
    {
        var fake = new FakeDispatcher().Setup<EchoCommand, string>("ok");

        await fake.Send(new EchoCommand("a"));
        await fake.Send(new EchoCommand("b"));
        await fake.Send(new EchoCommand("c"));

        fake.SendCount<EchoCommand>().Should().Be(3);
    }

    [Fact]
    public async Task LastSent_AfterMultipleSends_ReturnsLastOne()
    {
        var fake = new FakeDispatcher().Setup<EchoCommand, string>("ok");

        await fake.Send(new EchoCommand("first"));
        await fake.Send(new EchoCommand("last"));

        fake.LastSent<EchoCommand>()!.Text.Should().Be("last");
    }

    [Fact]
    public async Task AllSent_ReturnsAllCommandsOfType()
    {
        var fake = new FakeDispatcher()
            .Setup<EchoCommand, string>("ok")
            .Setup<AddCommand, int>(42);

        await fake.Send(new EchoCommand("a"));
        await fake.Send(new AddCommand(1, 2));
        await fake.Send(new EchoCommand("b"));

        fake.AllSent<EchoCommand>().Should().HaveCount(2);
    }

    // ─────────────────────────────────────────────
    //  WasPublished / PublishCount / LastPublished
    // ─────────────────────────────────────────────

    [Fact]
    public async Task WasPublished_AfterPublish_ReturnsTrue()
    {
        var fake = new FakeDispatcher();

        await fake.Publish(new PingEvent("ev"));

        fake.WasPublished<PingEvent>().Should().BeTrue();
    }

    [Fact]
    public async Task PublishCount_MultiplePublishes_ReturnsCorrectCount()
    {
        var fake = new FakeDispatcher();

        await fake.Publish(new PingEvent("1"));
        await fake.Publish(new PingEvent("2"));

        fake.PublishCount<PingEvent>().Should().Be(2);
    }

    [Fact]
    public async Task LastPublished_ReturnsLastPublishedEvent()
    {
        var fake = new FakeDispatcher();

        await fake.Publish(new PingEvent("first"));
        await fake.Publish(new PingEvent("last"));

        fake.LastPublished<PingEvent>()!.Message.Should().Be("last");
    }

    // ─────────────────────────────────────────────
    //  Streaming
    // ─────────────────────────────────────────────

    [Fact]
    public async Task SetupStream_ReturnsConfiguredItems()
    {
        var fake = new FakeDispatcher()
            .SetupStream<StreamNumbersCommand, int>(cmd => GenerateNumbers(cmd.Count));

        var results = new List<int>();
        await foreach (var item in fake.Stream(new StreamNumbersCommand(3)))
            results.Add(item);

        results.Should().BeEquivalentTo(new[] { 1, 2, 3 });
    }

    [Fact]
    public void Stream_NoSetup_ThrowsInvalidOperation()
    {
        var fake = new FakeDispatcher();

        var act = () => fake.Stream(new StreamNumbersCommand(5));

        act.Should().Throw<InvalidOperationException>().WithMessage("*No stream setup found*");
    }

    private static async IAsyncEnumerable<int> GenerateNumbers(int count)
    {
        for (int i = 1; i <= count; i++)
        {
            await Task.Yield();
            yield return i;
        }
    }
}
