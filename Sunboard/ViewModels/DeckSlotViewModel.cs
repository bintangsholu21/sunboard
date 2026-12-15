using System.Windows.Input;

namespace Sunboard.ViewModels;

/// <summary>
/// Represents one slot in the 4x3 (12-pad) Stream Deck grid, either holding a sound pad or an empty slot.
/// </summary>
public sealed class DeckSlotViewModel
{
    public DeckSlotViewModel(int slotNumber, SoundTileViewModel? sound, ICommand addSoundCommand)
    {
        SlotNumber = slotNumber;
        Sound = sound;
        AddSoundCommand = addSoundCommand;
    }

    public int SlotNumber { get; }
    public SoundTileViewModel? Sound { get; }
    public bool IsFilled => Sound is not null;
    public bool IsEmpty => Sound is null;
    public ICommand AddSoundCommand { get; }
}

/// <summary>
/// Represents a page indicator dot in the deck pagination bar.
/// </summary>
public sealed class PageDotViewModel
{
    public PageDotViewModel(int pageNumber, bool isCurrent, ICommand selectPageCommand)
    {
        PageNumber = pageNumber;
        IsCurrent = isCurrent;
        SelectPageCommand = selectPageCommand;
    }

    public int PageNumber { get; }
    public bool IsCurrent { get; }
    public ICommand SelectPageCommand { get; }
}
