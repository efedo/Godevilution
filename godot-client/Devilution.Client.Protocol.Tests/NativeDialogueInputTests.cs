using Godot;
using Xunit;

namespace Devilution.Client.Protocol.Tests
{
    public sealed class NativeDialogueInputTests
    {
        [Theory]
        [InlineData("escape")]
        [InlineData("left")]
        [InlineData("right")]
        public async Task EscapeAndWorldClicksUseTheSameSpeechDismissal(string gesture)
        {
            await using var client = new Main();
            var calls = 0;
            client.OpenTestDialogue(() => calls++);
            var input = gesture switch {
                "escape" => (InputEvent)new InputEventKey { Keycode = Key.Escape, Pressed = true },
                "left" => new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true },
                _ => new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true },
            };

            Assert.False(client.HandleTestDialogue(new InputEventKey { Keycode = Key.Escape, Pressed = true, Echo = true }));
            Assert.Equal(0, calls);
            Assert.True(client.HandleTestDialogue(input));
            Assert.False(client.HandleTestDialogue(input));
            Assert.Equal(1, calls);
        }
    }
}

namespace Devilution.Client
{
    public partial class Main
    {
        internal bool HandleTestDialogue(InputEvent input) => TryDismissQuestText(input);

        internal void OpenTestDialogue(Action stopSpeech) => hud.DialogueDismissed = stopSpeech;

        private sealed partial class HeadlessHud
        {
            internal Action? DialogueDismissed { get; set; }

            internal bool TryDismissNativeDialogue()
            {
                if (DialogueDismissed is not { } dismiss)
                    return false;
                DialogueDismissed = null;
                dismiss();
                return true;
            }
        }
    }
}

namespace Godot
{
    public enum Key { Escape }
    public enum MouseButton { Left, Right }
    public class InputEvent { public bool Pressed { get; init; } }
    public sealed class InputEventKey : InputEvent
    {
        public Key Keycode { get; init; }
        public bool Echo { get; init; }
    }
    public sealed class InputEventMouseButton : InputEvent { public MouseButton ButtonIndex { get; init; } }
}
