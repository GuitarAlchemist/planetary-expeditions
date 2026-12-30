namespace PlanetaryExpeditions;

/// <summary>
/// How far PLANETARY_CLEAR_LIGHT may go at a place. The common exposure is chosen for Jezero, whose ground it makes as clear as in a Navcam
/// picture of sol 709. In the published pictures of nearly every other landing place the ground is darker, and the sky two to four times as
/// bright as the ground: 1.8 keeps that. Where no lander stood, the number is a choice.
/// </summary>
internal static class PlaceExposure
{
    internal static float AtMost(string place) => place switch
    {
        "viking1" or "viking2" or "pathfinder" or "spirit" or "opportunity-eagle" or "victoria" or "phoenix" or "insight" => 1.8f,
        "gale-namib" => 2.2f, // its picture is clearer than the others, and white-balanced
        "valles-candor" => 1.7f, // no picture from the ground, here and below; the palest rock
        "hellas-rubans" or "olympus-pangboche" => 1.8f,
        "argyre-galle" => 2.9f, // the darkest: 1.8 would leave it dull
        _ => float.PositiveInfinity,
    };
}
