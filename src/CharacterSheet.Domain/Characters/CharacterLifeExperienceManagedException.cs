namespace CharacterSheet.Domain.Characters;

public sealed class CharacterLifeExperienceManagedException()
    : InvalidOperationException("Verified Life Experiences require an authorized transition.");
