# What AirPods Max expose over USB-C on Windows

Read-only observations from one headset (USB vendor `05AC`, product `1117`). No commands were sent to it.

| Interface | What Windows sees | Useful for |
|---|---|---|
| Audio output | 24-bit, 48 kHz stereo | Playback |
| HID, consumer control | 3 button groups, input only | Media and volume controls |
| HID, vendor-defined (`FF00:0001`) | 64-byte reports, input only | Unknown |
| Two more audio-named interfaces | Present, but Windows reports an error state | Unknown |

- **Noise control:** neither HID interface declares an output or feature report, so there is no documented way to send
  a command through them.
- **Battery:** Windows shows no battery property. The vendor-defined interface sent nothing during 30 seconds of
  listening while idle.

Not tried: listening while pressing buttons, taking the headset off or changing its charge, and the two interfaces in
an error state. Apps that offer noise control on Windows use Apple's accessory protocol over Bluetooth instead.
