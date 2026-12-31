"""Makes the sounds of the interface from nothing: python tools/make-sounds.py

Each one is a few layers laid out to the tenth of a millisecond: a click with a body, drops of water, a trace of
glass and some air, in one small room. All the drops are tuned to the same scale, so that two sounds at once agree.
The times follow the springs of the animations: the glass of a bar passes its size 0.29 s after it begins to open.
Needs numpy and scipy.
"""
import pathlib
import wave

import numpy as np
from scipy.signal import butter, fftconvolve, sosfilt

RATE = 48000
OUT = pathlib.Path(__file__).parent.parent / "src/GameHub.App/Sounds"
rng = np.random.default_rng(7)
# G major pentatonic.
# Everything lives in the low and middle notes: high ones tire when they are heard all day, and sound like a toy.
G2, D3, G3, A3, D4, E4, G4, A4, B4, D5, E5, G5 = 98, 146.8, 196, 220, 293.7, 329.6, 392, 440, 493.9, 587.3, 659.3, 784


def seconds(n): return np.arange(int(n * RATE)) / RATE
def band(x, low, high, order=2): return sosfilt(butter(order, [low, high], "band", fs=RATE, output="sos"), x)
def below(x, f, order=2): return sosfilt(butter(order, f, "low", fs=RATE, output="sos"), x)
def above(x, f, order=2): return sosfilt(butter(order, f, "high", fs=RATE, output="sos"), x)
def soft_start(x, ms): n = max(1, int(ms * RATE / 1000)); x[:n] *= 0.5 - 0.5 * np.cos(np.pi * np.arange(n) / n); return x


def bubble(note, decay, rise):
    t = seconds(decay * 9)
    pitch = note * (1 + rise * (1 - np.exp(-t / (decay * 1.1)))) / (1 + rise * 0.55)
    # Never quite round: its surface trembles while it closes.
    pitch = pitch * (1 + 0.006 * np.sin(2 * np.pi * 61 * t + rng.random() * 6) * np.exp(-t / decay))
    phase = 2 * np.pi * np.cumsum(pitch) / RATE
    tone = np.sin(phase) + 0.13 * np.sin(2.02 * phase + 0.4) * np.exp(-t / (decay * 0.35))
    return soft_start(tone * np.exp(-t / decay), 1.4)


def drop(note, decay=0.05, rise=0.35, wet=0.12):
    """A drop of water: the skin gives way, a bubble closes and its tone climbs while it dies away, and two or three
    tiny ones follow. `rise` is how far it climbs, as a share of the note."""
    out = bubble(note, decay, rise)
    for i in range(3):
        at, small = int(rng.uniform(0.003, 0.011 + 0.35 * decay) * RATE), bubble(note * rng.uniform(1.55, 2.6), decay * rng.uniform(0.16, 0.3), rise * 1.3)
        n = min(len(small), len(out) - at)
        out[at:at + n] += small[:n] * rng.uniform(0.05, 0.13)
    t = np.arange(len(out)) / RATE
    noise = rng.standard_normal(len(out))
    skin = band(noise, 1300, 4200)[: len(t)] * np.exp(-t / 0.0016)
    # The water around it, which sounds only as long as the bubble moves it.
    body = band(noise, note * 0.8, note * 2.4)[: len(t)] * np.exp(-t / (decay * 0.5))
    return out + wet * skin + 0.11 * body / (np.std(body[: RATE // 100]) + 1e-9) * 0.5


def click(size=1.0, bright=1.0, body=1.0):
    """A small, well-made switch: contact, the case that answers, and a little weight."""
    t = seconds(0.09)
    contact = band(rng.standard_normal(len(t)), 2200, 7600) * np.exp(-t / 0.0007)
    case = sum(a * np.sin(2 * np.pi * f / size * t + p) * np.exp(-t / d) for f, a, d, p in
               [(860, 1.0, 0.0078, 0.3), (1480, 0.62, 0.0052, 1.1), (2420, 0.36, 0.0034, 2.0), (3900, 0.16, 0.0021, 0.7)])
    weight = np.sin(2 * np.pi * 150 / size * t) * np.exp(-t / 0.016)
    return soft_start(0.75 * bright * contact + 0.42 * case + 0.34 * body * weight, 0.25)


def thump(note, decay=0.05):
    """Weight: a felt hammer on thick wood. It falls onto its note, and its overtones let small speakers hint at it."""
    t = seconds(decay * 8)
    phase = 2 * np.pi * np.cumsum(note * (1 + 0.7 * np.exp(-t / 0.007))) / RATE
    x = np.sin(phase) + 0.42 * np.sin(2 * phase + 0.3) * np.exp(-t / (decay * 0.6)) + 0.2 * np.sin(3 * phase) * np.exp(-t / (decay * 0.35))
    felt = below(rng.standard_normal(len(t)), 900) * np.exp(-t / 0.004)
    return soft_start(0.6 * x * np.exp(-t / decay) + 0.35 * felt, 2.2)


def glass(note, length=0.35):
    """The rim of a thin glass, hardly touched."""
    t = seconds(length * 3.2)
    x = sum(a * np.sin(2 * np.pi * note * r * t + p) * np.exp(-t / (length * d)) for r, a, d, p in
            [(1, 1.0, 1.0, 0), (1.0022, 0.55, 0.95, 1.3), (2.756, 0.20, 0.42, 0.6), (5.404, 0.055, 0.2, 2.1)])
    return soft_start(x, 6)


def air(length, low, high, peak=0.4, turn=1.0):
    """A breath whose colour moves from `low` to `high` as it swells and leaves."""
    t = seconds(length)
    noise = rng.standard_normal(len(t))
    u = t / length
    shape = np.where(u < peak, np.sin(np.pi / 2 * u / peak) ** 2, np.cos(np.pi / 2 * (u - peak) / (1 - peak)) ** 2)
    a, b = band(noise, low * 0.7, low * 1.5), band(noise, high * 0.7, high * 1.5)
    mix = np.clip(u ** turn, 0, 1)
    return (a / np.std(a) * (1 - mix) + b / np.std(b) * mix) * shape * 0.25


def swell(note, to, length, peak=0.45):
    """A soft tone that glides, like something thick being drawn out."""
    t = seconds(length)
    u = t / length
    f = note + (to - note) * (1 - (1 - u) ** 2.4)
    shape = np.where(u < peak, np.sin(np.pi / 2 * u / peak) ** 2, np.cos(np.pi / 2 * (u - peak) / (1 - peak)) ** 2)
    return np.sin(2 * np.pi * np.cumsum(f) / RATE) * shape


def room(length, bright):
    """The two ears of a small, soft room."""
    t = seconds(length)
    ears = []
    for early in ([0.0071, 0.0127, 0.0193], [0.0089, 0.0113, 0.0231]):
        tail = below(rng.standard_normal(len(t)), bright) * np.exp(-t / (length / 6.5))
        tail[: int(0.004 * RATE)] = 0
        tail = tail / np.sqrt(np.sum(tail ** 2)) * 0.8
        for at, level in zip(early, (0.34, 0.26, 0.18)): tail[int(at * RATE)] += level
        ears.append(tail)
    return ears


def mix(name, layers, peak, wet=0.16, space=0.26, bright=5200):
    """layers: (seconds, level, pan from -1 to 1, sound). `peak` in dBFS sets how loud it is beside the others."""
    size = max(int(at * RATE) + len(x) for at, _, _, x in layers) + int(space * RATE)
    ears = np.zeros((2, size))
    for at, level, pan, x in layers:
        start, angle = int(round(at * RATE)), (pan + 1) * np.pi / 4
        ears[0, start:start + len(x)] += x * level * np.cos(angle) * 1.414
        ears[1, start:start + len(x)] += x * level * np.sin(angle) * 1.414
    middle = ears.mean(axis=0)
    out = np.array([ear + wet * fftconvolve(middle, wall)[:size] for ear, wall in zip(ears, room(space, bright))])
    # Nothing that rumbles in small speakers nor hisses in good ones.
    out = below(below(above(out, 58), 11000), 8500, 1)
    out *= 10 ** (peak / 20) / np.abs(out).max()
    # Ends where it can no longer be heard.
    loud = np.where(np.abs(out).max(axis=0) > 10 ** ((peak - 46) / 20))[0]
    out = out[:, : min(size, loud[-1] + int(0.012 * RATE))]
    fade = int(0.012 * RATE)
    out[:, -fade:] *= np.linspace(1, 0, fade) ** 2
    dither = (rng.random(out.shape) - rng.random(out.shape)) / 32768
    data = np.clip(np.round((out + dither) * 32767), -32768, 32767).astype("<i2")
    OUT.mkdir(exist_ok=True)
    with wave.open(str(OUT / f"{name}.wav"), "wb") as f:
        f.setnchannels(2); f.setsampwidth(2); f.setframerate(RATE); f.writeframes(data.T.tobytes())
    print(f"{name:9} {data.shape[1] / RATE * 1000:5.0f} ms  {data.nbytes / 1024:4.0f} KB")


# A bar opens: it comes loose, is drawn out, and closes on itself just as the glass reaches its size.
mix("open", [(0, 0.40, 0, click(1.25, 0.5)), (0, 0.34, 0, thump(G3, 0.035)), (0.004, 0.10, 0, air(0.32, 260, 950, 0.6)), (0.012, 0.15, 0, swell(G3, D4, 0.29, 0.62)),
             (0.115, 0.16, -0.16, drop(D4, 0.032, 0.18)), (0.284, 0.44, 0, thump(G3, 0.060)), (0.286, 0.46, 0.08, drop(G4, 0.042, 0.17)), (0.2875, 0.18, 0.08, click(1.05, 0.4, 0.4))], -14)
# And back, lower and shorter.
mix("close", [(0, 0.30, 0.08, drop(G4, 0.042, -0.16, 0.04)), (0.006, 0.07, 0, air(0.20, 800, 240, 0.3)), (0.020, 0.16, 0, swell(D4, G3, 0.20, 0.35)),
              (0.126, 0.50, 0, thump(D3, 0.060)), (0.128, 0.26, 0, drop(D4, 0.045, -0.10, 0.03)), (0.131, 0.20, 0, click(1.5, 0.3))], -15)
# A cover goes by: the notch of a fine wheel, in wood, with a bead of water on it.
for i, note in enumerate((D4, E4, G4, A4)):
    mix(f"tick{i + 1}", [(0, 0.56, 0, click(1.05 - i * 0.03, 0.45, 0.8)), (0.001, 0.26, 0, thump(note / 2, 0.018)), (0.0042, 0.46, 0, drop(note, 0.024, 0.24, 0.05))], -17, wet=0.08, space=0.12)
# The pointer brushes one: only the bead.
for i, note in enumerate((G4, A4, B4)):
    mix(f"brush{i + 1}", [(0, 0.16, 0, click(1.0, 0.35, 0.3)), (0.0015, 0.50, 0, drop(note, 0.019, 0.14, 0.02))], -24, wet=0.10, space=0.12)
# Another tab: two drops that answer each other.
mix("tab", [(0, 0.42, -0.2, click(1.1, 0.5)), (0.001, 0.26, -0.1, thump(G3, 0.030)), (0.003, 0.28, -0.2, drop(D4, 0.034, 0.14)), (0.062, 0.46, 0.2, drop(G4, 0.040, 0.16)), (0.0625, 0.20, 0.1, thump(G3, 0.035))], -15)
# Something is switched, or stays held.
mix("on", [(0, 0.70, 0, click(1.1, 0.6)), (0.034, 0.34, 0, thump(G3, 0.034)), (0.036, 0.40, 0, click(0.95, 0.5, 0.4)), (0.0385, 0.36, 0, drop(G4, 0.036, 0.14, 0.03))], -14, wet=0.09, space=0.15)
mix("off", [(0, 0.52, 0, click(1.05, 0.5)), (0.034, 0.60, 0, click(1.35, 0.4)), (0.035, 0.42, 0, thump(D3, 0.036)), (0.0365, 0.20, 0, drop(D4, 0.032, -0.10, 0.02))], -15, wet=0.09, space=0.15)
# A bar is drawn to its place: contact, weight, and the line of light answers.
mix("snap", [(0, 0.74, 0, click(1.2, 0.55, 1.3)), (0.001, 0.62, 0, thump(G3, 0.042)), (0.0032, 0.20, 0, drop(G4, 0.030, 0.06, 0)), (0.009, 0.030, 0.2, glass(D5, 0.12))], -14)
# A bar is let go: a round, deep drop, with the two beads it throws up.
mix("drop", [(0, 0.60, 0, drop(G4, 0.074, 0.24)), (0.0005, 0.55, 0, thump(G3, 0.075)), (0.001, 0.22, 0, click(1.6, 0.3)), (0.112, 0.18, -0.3, drop(D5, 0.032, 0.18)), (0.176, 0.09, 0.32, drop(G5, 0.026, 0.18))], -12, wet=0.18)
# A task is done, the one that may be a little proud: an open fifth, not a fanfare. And taken back.
mix("done", [(0, 0.56, 0, click(1.1, 0.6)), (0.002, 0.42, 0, thump(G3, 0.055)), (0.008, 0.34, -0.15, drop(G4, 0.042, 0.13)), (0.112, 0.52, 0.12, drop(D5, 0.056, 0.13)),
             (0.1125, 0.34, 0, thump(D3, 0.080)), (0.115, 0.042, 0.1, glass(G4, 0.24)), (0.119, 0.026, -0.1, glass(D5, 0.24))], -13.5, wet=0.18, space=0.34)
mix("undo", [(0, 0.40, 0, click(1.25, 0.4)), (0.005, 0.38, 0.1, drop(G4, 0.044, -0.10, 0.03)), (0.076, 0.36, -0.1, drop(D4, 0.050, -0.12, 0.03)), (0.077, 0.40, 0, thump(D3, 0.055))], -15)
# A note finds its place on the board: paper, and the table under it.
mix("note", [(0, 0.12, 0, air(0.075, 900, 1900, 0.35)), (0.040, 0.40, 0, click(1.45, 0.35, 1.2)), (0.041, 0.50, 0, thump(A3, 0.036)), (0.043, 0.22, 0, drop(A4, 0.034, 0.13, 0.02))], -15.5, wet=0.09, space=0.15)
# A game or a program starts: it gathers, and opens.
mix("launch", [(0, 0.60, 0, click(1.15, 0.6, 1.2)), (0, 0.36, 0, thump(G3, 0.050)), (0.004, 0.12, 0, air(0.40, 300, 1300, 0.45)), (0.006, 0.24, 0, swell(D3, G3, 0.33, 0.5)),
               (0.095, 0.22, -0.3, drop(D4, 0.036, 0.16)), (0.165, 0.26, 0.3, drop(G4, 0.040, 0.16)), (0.233, 0.62, 0, thump(G3, 0.100)), (0.235, 0.52, 0, drop(D5, 0.060, 0.14)),
               (0.238, 0.050, -0.2, glass(G4, 0.28)), (0.244, 0.028, 0.2, glass(D5, 0.26))], -12.5, wet=0.2, space=0.40)
# The library rises in 0.42 s, a larger pane and so a lower one; and goes in 0.2.
mix("stage", [(0, 0.24, 0, air(0.50, 150, 700, 0.58)), (0, 0.36, 0, swell(D3, G3, 0.44, 0.5)), (0.012, 0.24, 0, click(1.7, 0.3)),
              (0.300, 0.20, -0.2, drop(D4, 0.040, 0.15)), (0.398, 0.56, 0, thump(D3, 0.095)), (0.400, 0.42, 0.12, drop(G4, 0.054, 0.15)), (0.4015, 0.20, 0.1, click(1.35, 0.35)), (0.404, 0.028, 0, glass(G4, 0.26))], -13, wet=0.2, space=0.40)
mix("unstage", [(0, 0.13, 0, air(0.26, 700, 170, 0.3)), (0, 0.30, 0, swell(G3, D3, 0.26, 0.3)), (0.163, 0.50, 0, thump(D3, 0.070)), (0.165, 0.26, 0, drop(D4, 0.050, -0.10, 0.02))], -15)
