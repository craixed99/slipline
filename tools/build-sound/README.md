# The car's sound

Scripts that build the sound bank of the Audi, `Slipline/Sound/biturbo-v6.bytes`: a twin-turbo V6 with a loud exhaust, its pops
and bangs, and its turbos.

```bash
pip install numpy scipy soundfile
python tools/build-sound/build.py --fetch     # downloads the recordings once, then builds (about 15 seconds)
```

| Script | Does |
|---|---|
| `cycles.py` | reads the engine's speed out of a recording and cuts it into working cycles (two turns of the crankshaft) |
| `engine.py` | steady loops at 8 speeds under load and 7 off the throttle, each a walk through real cycles, all beginning at the same crank angle |
| `exhaust.py` | crackles and the burst of an upshift out of the same recording; bangs from explosions sent through a tail pipe |
| `turbo.py` | five releases of a real blow-off valve, freed from the car around them; whistle and compressor flutter, made of filtered noise |
| `bank.py` | writes the file; `Core/Audio/SoundBank.cs` reads it |

**In the game** `CarSoundModel` works out from the car's motion what the engine does (revs, gear, throttle, boost, when it pops),
`CarVoices` and `EngineMix` pick and mix the recordings for it, and `SoundOut` plays them. `CoreTests` checks the bank and a whole
drive; `dotnet run -c Release -- --wav drive.wav` in `unity/CoreTests` renders one to listen to.

**What was measured** in the recording and copied in `CarSoundModel`: off the throttle the exhaust pops about 25 times a second,
half of the pops within 31 ms of each other (11 to 90 ms), spread over 17 dB; an upshift is a burst of about 8 pops, 10 ms apart.
The microphone sat in a wind shield close to the exhaust, which swallows 7 to 11 dB between 0.8 and 7 kHz; `SHIELD` gives that back.

## Sources

| What | Recording | By | Licence |
|---|---|---|---|
| Engine, crackles, upshift | [Audi RS4 with Milltek exhaust](https://commons.wikimedia.org/wiki/File:Audi_RS4_with_Milltek_exhaust_-_engine_and_exhaust_sound_(YouTube_ujv2iRp8MYw).opus) ([video](https://www.youtube.com/watch?v=ujv2iRp8MYw)): a tuned RS4 with a V6 biturbo | RAUDI TT Racing | [CC BY 3.0](https://creativecommons.org/licenses/by/3.0/) |
| Blow-off valve | [Peugeot 406 Turbo with an HKS valve](https://commons.wikimedia.org/wiki/File:Peugeot_406_Turbo_(turbocharged,_HKS_blow-off_valve)_-_engine_and_exhaust_sound_(YouTube_kx0Tvu4_K04).opus) | nick7100 | [CC BY 3.0](https://creativecommons.org/licenses/by/3.0/) |
| Raw material of the bangs | [Freesound 117615](https://freesound.org/s/117615/), as cut for [ESC-50](https://github.com/karolpiczak/ESC-50) | soundmary | CC0 |

The first two ask for credit, which the game gives in its settings (`EngineProfile.credits`). All were cut, filtered and rearranged.
The recordings themselves stay out of the repository.
