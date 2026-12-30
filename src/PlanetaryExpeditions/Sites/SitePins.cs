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
          site.json 5693 d1cde7e29659f4bc2921e288dcef21b379f67e257e0b786d2b313eaf4210c1f4
          dunes.f32 26561952 7327a786b71533881fa345f02bc397150cdc1079578a8465986f893aae278546
          far.rgba16f 1620832 d25effe08ee33429404f131920a763b00a2eb6ec9428d319feca85ab8a8a33a4
          near.rgba16f 27306520 1920afa642eb1f96602fdbb7abefe3df374cbc6f128259e5a8e9d576f7087a79
          stone-shapes.f32 11160156 c44c6cc353ed418ce9f57bc2e6d5f7f6f1e98e25b4dbc535eafb225c2d933024
          stones.f32 1321736 1d429808dd98c32cf3aee79263621b7b81b601a8bb2ec46b5d6e1f0f1627ca36
          stones.rgba16f 26214400 bcfa1e9bdf5c85fc10e740f6d193e80f99215e4f9a7c0a54e668dfad8ee649a4
        jezero-delta
          relief.json 684 a0c08c0909f2a504d79d357f9693a411267e8daea25168b80c61db42fc531b4c
          relief.f32 1638400 ff5ea8e8e4795660139d675b68d83344b3febfd7daccf81a893ed1ace75c8e6f
          site.json 5760 ce8db86278407e4654b702457df553fe0f4974961f35ce77e9f1a4ad7444c267
          dunes.f32 7994448 cb035cbfa3b481f318dd6b1478d8378321c92539de50b6bef3bbb05b60e48c50
          far.rgba16f 1620832 68dfbdd5b494004938efc85c9ef9fd328881f4034678b50e12afa6149b46520b
          ledges.f32 45295848 89bdecfb8fc5289dde7936c393baa70bc0930e9047f738ff97291ca651645dd5
          near.rgba16f 27306520 201fcee45dccd3bc47f7ad8b3153329bdfd0e5b778b4549a23c5ad7b53f79cc1
          stone-shapes.f32 5701920 aa355f669f1fa4174c587eef5d8737701ca0c442716ec7b8a7d7d7e16b8c20cc
          stones.f32 3164200 7c07e9743f88cdfc9caf26f7ce8eae3582911f7b8306d8c30006e3949dc987a3
          stones.rgba16f 26214400 fedc5eb50bd415255083876aa5439377389514283358b8724cdaacd2ab6645fc
        jezero-sol-709
          relief.json 684 a0c08c0909f2a504d79d357f9693a411267e8daea25168b80c61db42fc531b4c
          relief.f32 1638400 ff5ea8e8e4795660139d675b68d83344b3febfd7daccf81a893ed1ace75c8e6f
          ground.json 2011 1730adb2f40a65d4496982c00197a2f1682ab06bf6f15fc5ac2c66a93a8dadbf
          ground.f32 10240000 b0b1556e0c42ff2ed63915d4b3928e3abb55291be09939919121aba6b4bf175b
          ground-state.u8 2560000 177251ddba2d6df408f67818b27892dddc17b1a7af8212473cab6858703ab57e
          ground-slabs.u8 2560000 72176c378fc578bf21e21f27d041a18e106dcaa9ec6acc953f81235bc0c1befe
          ground-tone.u8 2560000 717a7d3e705ca105b368b1fed1da96b5dfb63e8a6dc923a00f6dedfba406ad33
          ground-sky.u8 2560000 cfc9c836e6bf52bffc5295b5df6a5904515f47a3efe6883f7a05acb299b75320
          site.json 5406 e9c843ff598e325da7076d5288e1b3b5ac46535908cfa8f76a655ad9a3e1c29c
          far.rgba16f 1620832 68dfbdd5b494004938efc85c9ef9fd328881f4034678b50e12afa6149b46520b
          near.rgba16f 27306520 fdba448007427577f2c5285405e79ba52bbeeb0785c38cdd66e118b550a93357
          stone-shapes.f32 5701920 aa355f669f1fa4174c587eef5d8737701ca0c442716ec7b8a7d7d7e16b8c20cc
          stones.f32 848432 acd15a5a2dce00021ac8b1ddb5cf31c6c3010e028810fcf645c2adaefcbdd34c
          stones.rgba16f 26214400 37b451c1d8b2eefb7d7fe0df14c8de90a329e3cceff656625506aafcfc2fe319
        jezero-sol-709/affine
          ground.json 2706 af216384d3b6d9e09d416f01ff453004d89c3e2ba8c407eec902fc1ca8d9f30d
          ground-slabs.u8 2560000 d25d156a784a4a64393eba510f457da4aef96f6b1e842672a90679a4090ab7c1
          ground-tone.u8 2560000 39ee12f4ddaa9ec30ff50f40398f30a6cb0f117997b1abe01920f8e2caa6be76
          ground-fine.rgba8 44739240 9c9a199fd520ed054f149052626e4f4e61695b51c782747d016f219376fa1dea
          ground-seen.rgba8 13653260 b92ba7545ebc50dd1f38d3cc5ac09d1cf82e54303a29ab2c945c29de7fcd4df2
          site.json 5500 6678e54112b9063b80bd2eb936e7fa3dc647b4ba348a3a64dccf4c63e45d520c
          stones.f32 848432 5f60ec63bfb1dbdacfc4f88d5f4e7a96e7d54f4a46f482f25b16c13c72c6b140
        olympus-pangboche/briques
          site.json 6607 9cf7f9b71fe6b91caa32480076778fb4e40f44ece4d433a5303b69c1ab08f008
          far.rgba16f 14100664 76992b5bd00698ca0a34753664865a87494b2ac0f0ec988253e33ffc9d035cf5
          near.rgba16f 75245568 cc2b4d0bba7693e0e98cbdd06624d7f92ce990775c7de64058fd1470eff93ca4
          stone-shapes.f32 10142076 65069eee6a607c48c3b3d9c8ad6fa14355e899be91a9ca19e2bc4207c799b72f
          stones.f32 551668 62c6c2a870e04492c5a7dde84f6a4091b7832397ccdba28fdbe807acfee69673
          stones.rgba16f 29491200 8b2e3f6793946c1e171fd9343a071c2ef9b9a99bd20c0af27d61099f44775154
        hellas-rubans
          hellas-rubans.json 1596 5e88e40c8d27c13055b9b7ca522c263d5489e85f3e97431be95782e9349b9873
          hellas-rubans.f32 1643524 76838e5dc5c6706a014b7af4e547a499469d0723dc9dc0b3f6ffb4e232aa712c
          hellas-rubans-512.f32 1048576 79edd5d7a7b26c59b8a09d1f53e8860f66d1f5c3bfad4186377458ece6bc7129
        hellas-rubans/briques
          site.json 5009 da04c53947c47d4daabdd962d5eb7af16234307c646b35790e7240ea49077821
          far.rgba16f 100663280 2c793e97078adf189f31887a7f0a87286aed17e2760c5818dacd9ee28ca1e965
          near.rgba16f 75245568 28f59da8447df82201fb4ee5b8a82c14ac2ecb7f3db89da28add84b9e6e2fc3b
          stone-shapes.f32 7580580 1585d37c37031bcc3b896ba9286061731a6fdf36242c5f28fdd400a0999f465c
          stones.f32 3059992 4513288d62195d0b410b16dc57a8bfe1da4df6296277be934044d37c7513e2ca
          stones.rgba16f 29491200 91b9f2ed1952af48d08b06244473a73de152939e970724fd49057e8106ff8ee5
        argyre-galle
          argyre-galle.json 1593 68f8d19ac10f74020e67cda042e4bddb51805f22e2feee6c5de6e02c0cf50ff3
          argyre-galle.f32 1643524 fc273b07aaf9653f134ff5ef9fefeeb671f410caf1dbc1b21e48ca8b702843c7
          argyre-galle-512.f32 1048576 ae63f768f3c3be8077ef130f7d18bb97628048bdfc811bbaf8a353a8f66230a0
        argyre-galle/briques
          site.json 5395 20f0955c27165f17584804ebbd9ee5c35c17e8131f2ae4004c74810b8388e0f7
          far.rgba16f 100663280 9853a09e6edcfd6691d9f2ca597d032f83465978bea0db75265959414cd53598
          near.rgba16f 75245568 61a7b165e61e529c3f3f4329ac34fcfce489c8fbb90c44690802e345331c1947
          stone-shapes.f32 4368000 f310775e1a18584b9cf44a03c1ab258304a668964ebaa713491daebf4411b729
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
          site.json 4431 e10245e610a8ef60484e1ed452c4cefe2280880ab37d560e4bb2d4001ffde016
          far.rgba16f 5224912 38ff775fa398800944398bedc690c4ae69f3f1e117cc9ee2fd0d14072805e2b7
          near.rgba16f 75245568 8c8533a67df8611d42eef68fc241979e3b6c7596130063c055491746cab5d8fd
          stone-shapes.f32 2863896 2e723b279b36f79da410d2e30814bb6c1e9eca07acad568d83c8306c3b0c574c
          stones.f32 105820 ffee765b33b70cdeff01fb14de15039cddffd3d15b220237775cecb1351ed709
          stones.rgba16f 26214400 413259a00bf88ba7a8253b08f098070087fefe327a828908cdcc0f4d4aa42225
        phoenix
          phoenix.json 1796 bcca8867ac9d653672d7e0d35eb1d6522c8055bb70bd02357e61070afd737f39
          phoenix.f32 1643524 8bbd805cf6292a27b654670050df246bf18763b96ea7bacd88eef442421b654f
          tour.json 874 da8585fb871c93ed9a463ea0a778862c7f06d5f89b508ebb2934b7e70af01f5a
          tour.f32 1004004 de37b967e87b82d15d75cba805c987b124765558d17a529ac90e97ed8ae7e9d5
          horizon.json 909 d0b34a700877370f29ecb5ce45bb8f0c58be1725f3783d09839d5c5f3b811c90
          horizon.f32 1004004 cf93041e7bddc68d49ed5ea4c25819a204d33a09685f49b630e3e12ea4171d99
        phoenix/briques
          site.json 5364 dd4a6be6cf38b46c5b492c66e321d8cb5639fa981e02752c94f9fe70018f0abe
          far.rgba16f 5224912 ab9e7224f7b2bc4bf9aaff781170c89e0fe475b05d1cf49dc69c2707c49d71b8
          near.rgba16f 75245568 f6d9e5deee1b78d87925c49a7898c5e082b59fc96bc8d4583ae2d6180e062524
          stone-shapes.f32 4630416 6aa9e0238d0e831c3540b3ebf6c91e65fc571355e9c1ac21a348e628acaa8d31
          stones.f32 2535468 cbdc18ea0cd20933a8032a59a88fb4ba71231a705af83226a6d7f0eae9ea962e
          stones.rgba16f 26214400 eb65431f6c9f6a0596e05a00892d3af8ed4685ca000e719ca69edb7ddc3060ba
        viking1
          viking1.json 1580 3a687509b4f3e9eac50f1c5c06ec13d7dff381c296dd103ae9571dccd34b3e16
          viking1.f32 1310720 c9357bf06af921060086199139060ac4003d22d10308f760f241dbec0902ee0e
          tour.json 862 baf6c059286b7f06d56ef0dddf58505fbc57a58dc89e3bfe5cf3c55ae3530aca
          tour.f32 1004004 1565a742dec9b4e8c79befa124bbbee0c6a718777b1e730a25fbbe126e280244
          horizon.json 897 4b36c6f25819e6cd6f7ba6fa2a5c30312973a735c59cfb3a1f7be15f7a433906
          horizon.f32 1004004 f6db4624f5ae4cfc2931b01af8f77e4df6ae2e83f2fde2b87c3092595ac564d5
        viking1/briques
          site.json 6775 c7e84027eef7e51715ec12b3cb0f43e534054005ffe8bd6f03320aa8d837e41f
          far.rgba16f 5224912 988699411b8b572a37139c02faacfde846f638cd247fec746738b6628bb29b0e
          near.rgba16f 44739240 5b839d2d09d7c00233b57d43cbd6b10b70367030e409ae7ecd816d27fc5354be
          stone-shapes.f32 10855824 93acb0fa6cb2518f9274bd9a3ca2f3fa2df20e094db4b1e8a9561a7d419c05cb
          stones.f32 2460328 229307d2b84ef153538155ae2bff1137f058af148c3f061b5bdde8b82dac26eb
          stones.rgba16f 29491200 378c66c16363482079a0cf75537dc915640e8b2da9d7bcc3c55f245f1b3f7e27
        viking2
          viking2.json 1569 650f3a163078c6a61542785d9b135be5ce0fd4ed4332a0f9429d3d2ca9fb7212
          viking2.f32 1310720 bf18eaa9a98a7be3e3263a7e835a61c1d2e4b190bcef3f7611e5b1c6f28415cb
          tour.json 850 dfda402a8fad01c15b2860a7790ad026247724840f473f8feed577c5b67b4e33
          tour.f32 1004004 de308e9585204f865f95c9be2fbd3569444dd3e00a73e88ec44dccfb35c48b10
          horizon.json 885 a6651cca84b5fe6a64b91dcaf1f52cc993ff9264661df9d1a6ce4021938a0bc5
          horizon.f32 1004004 586df9dc6dcebea03411ac94097f50690eee02fe9a232145003d8072cb26404b
        viking2/briques
          site.json 6580 cedf882e2360f87448fe38a200a3c512c1b57f3436fd92d208709f12db5263bf
          far.rgba16f 5224912 5191178334b4ab7c731f496fa5d79e16576ec69caa06d663b433f77fd5994934
          near.rgba16f 44739240 97944d83bdfe7e2c213c5e85144aff2723d7c86585ab3e86a76da593a60c079d
          stone-shapes.f32 9261336 b2e985c8251372cb32a60465f8978ac0b08ce7fcd3d041a4ffbd91948f9b2d52
          stones.f32 2994784 00dca5e4890c1f63cfa714d282ee299f926cbf96f51bcfb54bef0a43071f2ffe
          stones.rgba16f 29491200 114a3fd1fe435a8691ced1630289e062bef648cf897dba5e0baba9e86171dc4c
        pathfinder
          pathfinder.json 1587 b50f677dc963f2333a7b54484a7a858ebc3493a6ad04ed4d0b9bb5dbea203ed7
          pathfinder.f32 1310720 2a9231e39ef9a4e2a1f0e251e929dfacd743d932ae8c1f7b0bc3355bd1a637ed
          tour.json 870 c1d308ec82e180fc7f82871c53474b88c328d1e1c9f0fc4a8dc8fcab5235a890
          tour.f32 1004004 11a19bfaaefd670b84f912872acd245c026833ef397fa144fd20a6792b62b72d
          horizon.json 905 b6e737a54a2044cd206a87750223770150710a660bea4519a7c29c3b80a8dc8d
          horizon.f32 1004004 77a3b28aa6ebd108cac3bc048e427a91062c0227c31247926748aad072150610
        pathfinder/briques
          site.json 6633 5e5dd2f197a79e257319f135205d9c48ecf817fb39157d1d27de08347ba19832
          far.rgba16f 5224912 84d03da72172ebe092817fd6b63dea8675f26a042bcf34fbe8f5e27ad0099269
          near.rgba16f 44739240 8e2ec920ec2f1779c9ad7b7ab2a3550eb500998b998992902cdf2ed57ab614b5
          stone-shapes.f32 9738792 f3500f18e271cd61769160c6007b7cb5491455ef54ae3e5e84786b5fb765556a
          stones.f32 3686228 87402bc3be4af82dc2c0e9dee8272c60bb77ce14a7b9c2c3f4bda6c1772b29d4
          stones.rgba16f 29491200 e3fabd8af777e408aa2125a8487e602b3de140925af589845364d36502f2e6f1
        spirit
          spirit.json 1578 7eadfe8e3eb4a4be9e5aebebbc9c9afa182b7c01af6f75d94b86a3fc50b9a74a
          spirit.f32 1310720 8b19b46b8e1358d34bab7ec9d9c725912608b1dd802c0621a9f8bac06013d6b9
          tour.json 858 f836c6ed65f1e47fc146b22937ab334ab0cd69093cc47d9694e2b94c6cc71a6d
          tour.f32 1004004 8775423b343c981702aa68f91c3285b88b4aa20e6926aeb82616dc5199dc6ef6
          horizon.json 893 abd08cb513a2b692083956b85594bf1b7f1223592d0111cad453b9bc2abef460
          horizon.f32 1004004 67e2ed75286d10fcc3ceca7e3c6834c6a844de5b293e9b376524d4058870fb21
        spirit/briques
          site.json 6541 103d837ee81fd25d03eec5d3c9edb1c5986bb8686572a2a80967eba49ca73bcd
          far.rgba16f 5224912 68d27a3e957eddaa73244d218e53bc5812b9cc8df5e4c4fd17025400806630de
          near.rgba16f 44739240 7e88f9dd9a2e73bca8f5f50cacb03f677d8e0a9c935efa0a21e9880e7f99a325
          stone-shapes.f32 9232272 1a8b608303c737e29703defe02e7765d60a4bca5b8c9690bc336ce0ad789007a
          stones.f32 1575756 d61d175e0ac5303004150955201dcc933f67da2b3471726d3b24782b6b29daab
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
          site.json 5188 e3d9f649115981b3900bd0312a3e1d766e0bbe4805a239fb09fefb8f07184577
          dunes.f32 8332704 d45aca2abbc45391f7cbd84e5d82164622410277156a2e9291857aa062b0de70
          far.rgba16f 14100664 9d2dbe4b67bfefef1edab2ea6325fc9e6c8ece63aba5954f2122947566472b3d
          near.rgba16f 27306520 208c46b279e8aecd1811866e203884315a3b7f456b37eaf579363c2551ffd0fb
          stone-shapes.f32 2802576 92bda27db35ba11c16e29488c2fb8c9531cbe9bc61ff392b298609b154d5cfa6
          stones.f32 653848 f53b0af2ac90a693e2903be56c7a0f5f3c8614c8c6a9300d9e87d5083023b63c
          stones.rgba16f 26214400 e3f2c429c5d4e9975c68a600475981eb6a033e47c6b5ce9245539ac3e41fa695
        insight
          insight.json 1577 e1936317768d0811a26ebffa0bc5255c690c995c328cfaf616a4d14462777d9e
          insight.f32 1310720 228ed1903ce020ea28860b086b748f4e9d88f934297823ce9f65f7899fafa173
          tour.json 857 c1aa0a231c4ab17cf1b8f1eefc177c018f25c08e973b3da4297352e204baf17a
          tour.f32 1004004 7f04a2bc29f707a4a45cd2eb155a0ba1d1c69f1cf4f0de374071ec6d214b51d8
          horizon.json 892 aa10468b54c218b65e1d8fa1f16185b72d4463e0e3ea92fceb893f2777b1c914
          horizon.f32 1004004 2147e2939b2fc19f0c5bc4a1c142e5a86ac73add5448a08a9215805c4f76d475
        insight/briques
          site.json 4983 7e43d3fea7d235ef5cc0257a4cf7c218a06c52220a7bfc7ea0a15809ae411c61
          far.rgba16f 5224912 b87d1a277fd6f593f597c3590e2ebb638f4317b4f0138f30692b40c1e7d34070
          near.rgba16f 75245568 054bfb898afbde02a5f90fe946c4eae15b5591cbeafa48bc2b27908aa0e2d6b2
          stone-shapes.f32 3031644 4934078c78f5dffb326c50c63980a8461eeb6b06dc0aa261ce409bcaacf792dd
          stones.f32 583648 31b71137fa22daddaf72883bdba0007355d8aca2cfa59a97a797630677738b23
          stones.rgba16f 26214400 58bb51860291e361aa75e62c8bcb9a401ff8eb3f4f5d6a0346b278db7dad00e9
        victoria
          victoria.json 1575 bb4a2395b671fbc3c4ddc741bcdca5ace453a61a74ff7e263621960a627532d7
          victoria.f32 3456000 ab425d390e0197f46827212f964cf9ccd8fde44c98b355393c1ca75d443df5cf
          tour.json 858 500e189a2de698d07ac09c5662befd598546a99cc5f2433882f4212f6659090f
          tour.f32 1004004 a2d1a0ae727c74bf81f11e8448d1b5266ed1eac8e4157c927fd2c4aec83a499f
          horizon.json 893 06cc55ddd4dc6f48016c692ccd0473d41a34aa81a0b464caeaa37a6c25a64841
          horizon.f32 1004004 80d71dd3bcaaccb5aafef216bcec0454bda977e461b3947ccb4c4c19b3086f40
        victoria/adouci
          victoria-adouci.f32 3456000 57a514ede302a41885bb44ee1b28d03bcf303e523fb24a4e88a15b121e803001
        victoria/briques
          site.json 5600 dd9911196ced7714e5b0960c59478fd8eb787ff36ff637078ade2670ec7d4bac
          far.rgba16f 5224912 6528d0bc295951d925cb8252e888dfaf3545a53bc3d5720757aa2510a2831663
          near.rgba16f 167946632 81c4aeecb84675ca23b8630cf0b380edcd3cce95c7bbce4eb3eb06e33e32da06
          stone-shapes.f32 5452776 b9f9043cb3fc1e0eb3db0ab246d41dfa06aa29304971eb5873ec6557171c41c5
          stones.f32 249236 890cbc22092072e9647eccd5bc210fb20e6e292ec094b3368a56497c9d7b517a
          stones.rgba16f 29491200 052d551aaaaa59b9af7ef1f0fcbf82b551f4071c5223839a159862459f14c906
        """;

    private static readonly FrozenDictionary<string, PinnedFile[]> Folders = Parse(Known);

    public static IReadOnlyDictionary<string, PinnedFile[]> All => Folders;

    /// <summary>Opens the files of one folder of a place, all or none. They stay open, and what is read is what was checked.</summary>
    /// <exception cref="InvalidDataException">A file is not the one the app knows, or the way there goes through a link.</exception>
    public static PinnedFolder Open(string folder, string known, CancellationToken stop = default, PinnedFolder? under = null) => new(Path.GetFullPath(folder), Folders[known], stop, under);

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
