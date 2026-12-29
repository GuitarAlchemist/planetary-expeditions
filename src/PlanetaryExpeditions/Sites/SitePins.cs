using System.Collections.Frozen;
using System.Globalization;

namespace PlanetaryExpeditions;

/// <summary>
/// Every file of a place that is not already sealed by a profile of its own: its length and its fingerprint, descriptions included. A
/// description says where its tile lies, how wide it is and which other files belong to it, so it is known to the byte like the rest.
/// Whoever changes a file and writes its new fingerprint into the description beside it changes the description, and both are refused.
/// TO CHANGE A PLACE'S FILES: replace its block here with what experiments/sites-check prints for "--pins FOLDER".
/// </summary>
internal static class SitePins
{
    public const string SiteFile = "site.json";

    // A folder, under the folder of the places, then its files: name, bytes, SHA-256.
    private const string Known = """
        jezero-arrivee-roches
          site.json 5513 2d7e99e918ebe6f32ce7a1e41623f781344a46b5c970aeaad361a85e0dfae40b
          dunes.f32 26561952 7327a786b71533881fa345f02bc397150cdc1079578a8465986f893aae278546
          far.rgba16f 1620832 d25effe08ee33429404f131920a763b00a2eb6ec9428d319feca85ab8a8a33a4
          near.rgba16f 27306520 1920afa642eb1f96602fdbb7abefe3df374cbc6f128259e5a8e9d576f7087a79
          stone-shapes.f32 11160156 53d502f49672d36e397045d214033dc567c07b3bfad136f994fa35434c9b8c9d
          stones.f32 1321736 1d429808dd98c32cf3aee79263621b7b81b601a8bb2ec46b5d6e1f0f1627ca36
          stones.rgba16f 26214400 a4890ee43a90ce180d55d027a86978e667292ab6f95d8eb6bb0cece0ec54858f
        jezero-delta
          relief.json 684 a0c08c0909f2a504d79d357f9693a411267e8daea25168b80c61db42fc531b4c
          relief.f32 1638400 ff5ea8e8e4795660139d675b68d83344b3febfd7daccf81a893ed1ace75c8e6f
          site.json 5656 08f2d6e22214324c8cedff083e9a5c35be9db9a604315c38060a9b5797d8429a
          dunes.f32 7994448 cb035cbfa3b481f318dd6b1478d8378321c92539de50b6bef3bbb05b60e48c50
          far.rgba16f 1620832 68dfbdd5b494004938efc85c9ef9fd328881f4034678b50e12afa6149b46520b
          ledges.f32 45295848 89bdecfb8fc5289dde7936c393baa70bc0930e9047f738ff97291ca651645dd5
          near.rgba16f 27306520 201fcee45dccd3bc47f7ad8b3153329bdfd0e5b778b4549a23c5ad7b53f79cc1
          stone-shapes.f32 5701920 d172b10a795a41655646dc4fa4711736f0225ed6fda88ccb6ea0846927b4400d
          stones.f32 3164200 7c07e9743f88cdfc9caf26f7ce8eae3582911f7b8306d8c30006e3949dc987a3
          stones.rgba16f 26214400 fedc5eb50bd415255083876aa5439377389514283358b8724cdaacd2ab6645fc
        olympus-pangboche/briques
          site.json 6380 b64d144352d3fdd7350a549079b5874f1660e69c0033f1eb9c7a0df69508db57
          far.rgba16f 14100664 76992b5bd00698ca0a34753664865a87494b2ac0f0ec988253e33ffc9d035cf5
          near.rgba16f 75245568 cc2b4d0bba7693e0e98cbdd06624d7f92ce990775c7de64058fd1470eff93ca4
          stone-shapes.f32 10690848 7b6072e0533dd3bf32ec2b6815a427cdbe54562cfbb238562c824a09df5d8edf
          stones.f32 551668 62c6c2a870e04492c5a7dde84f6a4091b7832397ccdba28fdbe807acfee69673
          stones.rgba16f 29491200 1b8e9d148111ca0be3bfdb35ce50493a3344e7de761ae4ca481d16df29f47409
        hellas-rubans
          hellas-rubans.json 1596 5e88e40c8d27c13055b9b7ca522c263d5489e85f3e97431be95782e9349b9873
          hellas-rubans.f32 1643524 76838e5dc5c6706a014b7af4e547a499469d0723dc9dc0b3f6ffb4e232aa712c
          hellas-rubans-512.f32 1048576 79edd5d7a7b26c59b8a09d1f53e8860f66d1f5c3bfad4186377458ece6bc7129
        hellas-rubans/briques
          site.json 5313 6e9a112a1145022eff7d7b7185d569a8252880f2b4e4724a7be4b61ff3ac2561
          far.rgba16f 100663280 2c793e97078adf189f31887a7f0a87286aed17e2760c5818dacd9ee28ca1e965
          near.rgba16f 75245568 ac2cee35e149b0f2daa7291472345e563b6bca72d6009ac2aec6519284e08e53
          stone-shapes.f32 5207244 3b4c50aec2c392a578c1535d6a5858bfdd9c6c6bf768360f4a484692534faa84
          stones.f32 1885416 cd58ff052979d432a4ed1c9bb67c279a6071ba356d8859db14280d2879808270
          stones.rgba16f 26214400 962c83056588961c7059246c09a00ba0a4abd2209189310b83742efe84aee0c6
        argyre-galle
          argyre-galle.json 1593 68f8d19ac10f74020e67cda042e4bddb51805f22e2feee6c5de6e02c0cf50ff3
          argyre-galle.f32 1643524 fc273b07aaf9653f134ff5ef9fefeeb671f410caf1dbc1b21e48ca8b702843c7
          argyre-galle-512.f32 1048576 ae63f768f3c3be8077ef130f7d18bb97628048bdfc811bbaf8a353a8f66230a0
        argyre-galle/briques
          site.json 5395 e11bf1b1542d0d9c2537ffd9f5e604784467245c76ec395cdd679d73c8224df3
          far.rgba16f 100663280 9853a09e6edcfd6691d9f2ca597d032f83465978bea0db75265959414cd53598
          near.rgba16f 75245568 61a7b165e61e529c3f3f4329ac34fcfce489c8fbb90c44690802e345331c1947
          stone-shapes.f32 4368000 a8d703629e5ddbba1e8d4c7db991ce7290cc7ff63cee74108958bda445c8565d
          stones.f32 1860820 e524e499a0b94fe5ee52c38addc49557f3a42f2218273624a5b57e626a9e4d0f
          stones.rgba16f 26214400 cadf9a09280f6c7ebe2804061b61ce359a297a82c325bb49f107ad336f446507
        opportunity-eagle
          opportunity-eagle.json 1575 aca9308046dc69f45036c5139a4068bfead962d49af9e69b8a15f5861c3a161f
          opportunity-eagle.f32 4194304 bd421893b5d8c6435d44d10eaff4ceef7ed35759ce59a8a5b1c956ad1fa0ac93
          tour.json 867 c66ade5e00072d9514c2979218d8796ad26b016c0ee6176b5fefba9e7711e693
          tour.f32 1004004 760eead8e9b83212c02706526bcd8e400abb460b9e0487f7327734eb889d3b33
          horizon.json 902 3d51c55ea6ab1709d8f120214ed1b2db922630880f79aaf50db0a54c09b501dd
          horizon.f32 1004004 0148a6563c0968254081910ce6ddf6a9823722c9cca93e6996ad93a10de9a761
        opportunity-eagle/briques
          site.json 4296 5224129dd0de5683a6e3d281b79c02979c40633cce28f2652af84eb6581057d4
          far.rgba16f 5224912 38ff775fa398800944398bedc690c4ae69f3f1e117cc9ee2fd0d14072805e2b7
          near.rgba16f 75245568 8c8533a67df8611d42eef68fc241979e3b6c7596130063c055491746cab5d8fd
          stone-shapes.f32 2863896 2cc6ca78eb69e408bb97f42eeb8a92bf8fede7bf05623513b68f23ac3e74a69b
          stones.f32 105820 7c122a236200228353c1cd2a8e55758b72dbfc8681e8f10d96be3a8efd7aadc7
          stones.rgba16f 26214400 413259a00bf88ba7a8253b08f098070087fefe327a828908cdcc0f4d4aa42225
        phoenix
          phoenix.json 1796 bcca8867ac9d653672d7e0d35eb1d6522c8055bb70bd02357e61070afd737f39
          phoenix.f32 1643524 8bbd805cf6292a27b654670050df246bf18763b96ea7bacd88eef442421b654f
          tour.json 874 da8585fb871c93ed9a463ea0a778862c7f06d5f89b508ebb2934b7e70af01f5a
          tour.f32 1004004 de37b967e87b82d15d75cba805c987b124765558d17a529ac90e97ed8ae7e9d5
          horizon.json 909 d0b34a700877370f29ecb5ce45bb8f0c58be1725f3783d09839d5c5f3b811c90
          horizon.f32 1004004 cf93041e7bddc68d49ed5ea4c25819a204d33a09685f49b630e3e12ea4171d99
        phoenix/briques
          site.json 5163 b7ec8b9877c5695f1a889b1a0d833a3860685338c0c2decbd2f4561f9d52e3af
          far.rgba16f 5224912 ab9e7224f7b2bc4bf9aaff781170c89e0fe475b05d1cf49dc69c2707c49d71b8
          near.rgba16f 75245568 f6d9e5deee1b78d87925c49a7898c5e082b59fc96bc8d4583ae2d6180e062524
          stone-shapes.f32 4630416 13f7d526e74ea4a7cb77da5acb479bfb48641c6b82acc23c82f721b735858f07
          stones.f32 2535468 fe6159aecec61780648f6198dd47541aeeea74bcf4ea593152f71dc9d35c5b9f
          stones.rgba16f 26214400 eb65431f6c9f6a0596e05a00892d3af8ed4685ca000e719ca69edb7ddc3060ba
        viking1
          viking1.json 1580 3a687509b4f3e9eac50f1c5c06ec13d7dff381c296dd103ae9571dccd34b3e16
          viking1.f32 1310720 c9357bf06af921060086199139060ac4003d22d10308f760f241dbec0902ee0e
          tour.json 862 baf6c059286b7f06d56ef0dddf58505fbc57a58dc89e3bfe5cf3c55ae3530aca
          tour.f32 1004004 1565a742dec9b4e8c79befa124bbbee0c6a718777b1e730a25fbbe126e280244
          horizon.json 897 4b36c6f25819e6cd6f7ba6fa2a5c30312973a735c59cfb3a1f7be15f7a433906
          horizon.f32 1004004 f6db4624f5ae4cfc2931b01af8f77e4df6ae2e83f2fde2b87c3092595ac564d5
        viking1/briques
          site.json 6701 ff2fd09d9a84d32b483c675e5d999a6dc5ec9bb57a84d089e588013b582c1cda
          far.rgba16f 5224912 988699411b8b572a37139c02faacfde846f638cd247fec746738b6628bb29b0e
          near.rgba16f 44739240 5b839d2d09d7c00233b57d43cbd6b10b70367030e409ae7ecd816d27fc5354be
          stone-shapes.f32 10855824 871902f1b40ff2f8fd257f91bc5d8c996a4b2d2fc4961b323a2125e4ad5e5e1f
          stones.f32 2460328 f5996ffdfc99315aec373e8cd46d85b1879c74873198010eb25da5292064c42e
          stones.rgba16f 29491200 378c66c16363482079a0cf75537dc915640e8b2da9d7bcc3c55f245f1b3f7e27
        viking2
          viking2.json 1569 650f3a163078c6a61542785d9b135be5ce0fd4ed4332a0f9429d3d2ca9fb7212
          viking2.f32 1310720 bf18eaa9a98a7be3e3263a7e835a61c1d2e4b190bcef3f7611e5b1c6f28415cb
          tour.json 850 dfda402a8fad01c15b2860a7790ad026247724840f473f8feed577c5b67b4e33
          tour.f32 1004004 de308e9585204f865f95c9be2fbd3569444dd3e00a73e88ec44dccfb35c48b10
          horizon.json 885 a6651cca84b5fe6a64b91dcaf1f52cc993ff9264661df9d1a6ce4021938a0bc5
          horizon.f32 1004004 586df9dc6dcebea03411ac94097f50690eee02fe9a232145003d8072cb26404b
        viking2/briques
          site.json 6509 93b6c6ff1f1af44c6d044ab927be5256ae705a421fd5db2b36e22d80fa47e848
          far.rgba16f 5224912 5191178334b4ab7c731f496fa5d79e16576ec69caa06d663b433f77fd5994934
          near.rgba16f 44739240 97944d83bdfe7e2c213c5e85144aff2723d7c86585ab3e86a76da593a60c079d
          stone-shapes.f32 9261336 5e24a299631e5ccbbd69406c737a3087b1939faf09e0a2db72fb634b6aa449d8
          stones.f32 2994784 0adf70d9a2b80a3170f1d69a558b0fabd6bc977ec401d76801ceb6f9cef361a0
          stones.rgba16f 29491200 114a3fd1fe435a8691ced1630289e062bef648cf897dba5e0baba9e86171dc4c
        pathfinder
          pathfinder.json 1587 b50f677dc963f2333a7b54484a7a858ebc3493a6ad04ed4d0b9bb5dbea203ed7
          pathfinder.f32 1310720 2a9231e39ef9a4e2a1f0e251e929dfacd743d932ae8c1f7b0bc3355bd1a637ed
          tour.json 870 c1d308ec82e180fc7f82871c53474b88c328d1e1c9f0fc4a8dc8fcab5235a890
          tour.f32 1004004 11a19bfaaefd670b84f912872acd245c026833ef397fa144fd20a6792b62b72d
          horizon.json 905 b6e737a54a2044cd206a87750223770150710a660bea4519a7c29c3b80a8dc8d
          horizon.f32 1004004 77a3b28aa6ebd108cac3bc048e427a91062c0227c31247926748aad072150610
        pathfinder/briques
          site.json 6562 c5c82cbaa3cc8b840df281bd4756b1c8ec12df1c553970d562a2b9a8a73c3cb0
          far.rgba16f 5224912 84d03da72172ebe092817fd6b63dea8675f26a042bcf34fbe8f5e27ad0099269
          near.rgba16f 44739240 8e2ec920ec2f1779c9ad7b7ab2a3550eb500998b998992902cdf2ed57ab614b5
          stone-shapes.f32 9738792 610943c9ef183389a242b510dd6f320036c9cedab560b01c58de2d151fa9e1f9
          stones.f32 3686228 b5608a65eddba791b9f5adb707f6294e581e8f5b64370cb6e271d98fc23ea8ff
          stones.rgba16f 29491200 e3fabd8af777e408aa2125a8487e602b3de140925af589845364d36502f2e6f1
        spirit
          spirit.json 1578 7eadfe8e3eb4a4be9e5aebebbc9c9afa182b7c01af6f75d94b86a3fc50b9a74a
          spirit.f32 1310720 8b19b46b8e1358d34bab7ec9d9c725912608b1dd802c0621a9f8bac06013d6b9
          tour.json 858 f836c6ed65f1e47fc146b22937ab334ab0cd69093cc47d9694e2b94c6cc71a6d
          tour.f32 1004004 8775423b343c981702aa68f91c3285b88b4aa20e6926aeb82616dc5199dc6ef6
          horizon.json 893 abd08cb513a2b692083956b85594bf1b7f1223592d0111cad453b9bc2abef460
          horizon.f32 1004004 67e2ed75286d10fcc3ceca7e3c6834c6a844de5b293e9b376524d4058870fb21
        spirit/briques
          site.json 6467 167a3e274407a77e5c277dfb37b22bc3a91e2f360b7d3e1a1cd50f4eebf7e2c9
          far.rgba16f 5224912 68d27a3e957eddaa73244d218e53bc5812b9cc8df5e4c4fd17025400806630de
          near.rgba16f 44739240 7e88f9dd9a2e73bca8f5f50cacb03f677d8e0a9c935efa0a21e9880e7f99a325
          stone-shapes.f32 9232272 a208086cefc816667ae2ca1e63bd7b8aa343b529e3203ecfcb8b129f1b0618e6
          stones.f32 1575756 0ae5a4a8275d25447539dcf96ce34745caae24c0b52bbbe1cc7076e643055d0f
          stones.rgba16f 29491200 dc0d8d7bdd31984d5bda0ed9eb6df6b8bf54a9b50c80957bd0c6918c9a9e0ce0
        gale-namib
          gale-namib.json 847 56a2363dff5ca800f78b9c352782417c29819773c431c0271b880474225d3b34
          gale-namib.f32 1638400 6ee07944cdec6eb3e590241c0e8c9d84601fc225fa7c903feb2ff194b839b962
          tour.json 853 b457aea2136111dce29403acfeea62f146445849f014bb97ccd5c32dbc277635
          tour.f32 1557504 ef68374025d88e2a536752d22ffe901f2ef919419cd60fbe5efa40a331c5d3f6
          horizon.json 862 c863fec2d87f6f37395a6980c3bb4ca6f9e954d18b1dad4c9df59d5080fb41ee
          horizon.f32 1847820 74084534ab6f6a73e0719db45b9abdaffb0160dd399fae5c5072649b38728ca7
          loin.json 896 1ff4bfbd0327dd8aa9e8ee26f3bce5fb63abf1bae659d6eec31343647dc28c8b
          loin.f32 1444804 d75fd9147b5031676861f8ecd0941fa7fc2cc8283c542b592fc1191a9083bf60
        gale-namib/briques
          site.json 5084 da60ed4a26d10482dca4f9a2637ffc7cec41bb7e54f219998a1c6217afdade75
          dunes.f32 8332704 d45aca2abbc45391f7cbd84e5d82164622410277156a2e9291857aa062b0de70
          far.rgba16f 14100664 9d2dbe4b67bfefef1edab2ea6325fc9e6c8ece63aba5954f2122947566472b3d
          near.rgba16f 27306520 208c46b279e8aecd1811866e203884315a3b7f456b37eaf579363c2551ffd0fb
          stone-shapes.f32 2802576 b7f054bc16131c8e385142b1a00f9e986f2c6523585cbe612efda839453b3f0b
          stones.f32 653848 f53b0af2ac90a693e2903be56c7a0f5f3c8614c8c6a9300d9e87d5083023b63c
          stones.rgba16f 26214400 e3f2c429c5d4e9975c68a600475981eb6a033e47c6b5ce9245539ac3e41fa695
        """;

    private static readonly FrozenDictionary<string, PinnedFile[]> Folders = Parse(Known);

    public static IReadOnlyDictionary<string, PinnedFile[]> All => Folders;

    /// <summary>Opens the files of one folder of a place, all or none. They stay open, and what is read is what was checked.</summary>
    /// <exception cref="InvalidDataException">A file is not the one the app knows, or the way there goes through a link.</exception>
    public static PinnedFolder Open(string folder, string known, CancellationToken stop = default) => new(Path.GetFullPath(folder), Folders[known], stop);

    /// <summary>The same for bricks whose folder a person names. It is known by its description.</summary>
    public static PinnedFolder OpenBricks(string folder)
    {
        var full = Path.GetFullPath(folder);
        var known = Folders.Where(f => f.Value.Any(IsSite)).Select(f => (f.Key, Site: f.Value.Single(IsSite).Forms[0])).ToArray();
        var (_, form) = PinnedFolder.ReadOne(Path.Combine(full, SiteFile), [.. known.Select(k => k.Site)]);
        return Open(full, known.First(k => k.Site == form).Key);

        static bool IsSite(PinnedFile file) => file.Name == SiteFile;
    }

    private static FrozenDictionary<string, PinnedFile[]> Parse(string text)
    {
        var folders = new Dictionary<string, List<PinnedFile>>(StringComparer.Ordinal);
        List<PinnedFile>? files = null;
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            if (!line.StartsWith(' ')) folders.Add(line, files = []);
            else if (line.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var name, var bytes, { Length: 64 } sha256]) files!.Add(new(name, new PinnedForm(int.Parse(bytes, CultureInfo.InvariantCulture), sha256)));
            else throw new FormatException($"not a pinned file: {line}");
        }

        return folders.ToFrozenDictionary(f => f.Key, f => f.Value.ToArray(), StringComparer.Ordinal);
    }
}
