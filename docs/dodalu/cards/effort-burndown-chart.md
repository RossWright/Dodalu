# Effort burndown chart

Follow-up to #00022 (first effort slice ships without charts).

## Intent

From card effort history (and later stage/bucket aggregates if useful), open a
popup with a line chart:

- Vertical axis: effort
- Horizontal axis: time
- One series: remaining effort over time
- One series: cumulative effort spent over time

Remaining should trend down as spent trends up for healthy burn.

## Notes

- Bubble click on cards is reserved for **Add work** in #00022; chart needs
  another entry (hover menu, edit popup action, or dedicated control).
- Charting library / custom Skia TBD when this card is pulled.
