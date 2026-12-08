// Draws a deck's stats as one picture, laid out like Decklog Viewer's stats page.
// Used by the overlay (what viewers see) and the dock (hover preview).
function drawStats(stats, dark) {
  const width = 640, left = 20, inner = width - 40, scale = 2;   // 2x so it stays sharp when enlarged
  const headerHeight = 20 + stats.header.length * 28;
  const subRows = stats.subCounts.length;
  const height = 12 + headerHeight + stats.charts.length * 196 + 12 + stats.counts.length * 28 + 16
    + (subRows ? Math.max(40, subRows * 28) + 24 : 0);

  const canvas = document.createElement('canvas');
  canvas.width = width * scale;
  canvas.height = height * scale;
  const g = canvas.getContext('2d');
  g.scale(scale, scale);

  const ink = dark ? '#e8e8ea' : '#222222';
  const muted = dark ? '#a9adba' : '#696969';
  const barColors = { Yellow: '#faed00', Green: '#25ad47', Red: '#e72f1e', Blue: '#0091d8',
                      White: '#c8c8d2', Purple: '#8c50be', Neutral: '#8c8c8c' };

  const font = (size, bold) => `${bold ? '600 ' : ''}${size}px "Segoe UI", sans-serif`;
  function write(text, x, y, size, color, options = {}) {
    g.font = font(size, options.bold);
    g.fillStyle = color;
    g.textAlign = options.align || 'center';
    g.textBaseline = 'middle';
    g.fillText(text, x, y, options.max);
  }
  function rounded(x, y, w, h, radius, color) {
    g.fillStyle = color;
    g.beginPath();
    g.roundRect(x, y, w, h, radius);
    g.fill();
  }
  function box(x, y, w, h, color) {
    g.fillStyle = color;
    g.fillRect(x, y, w, h);
  }

  rounded(0, 0, width, height, 18, dark ? '#1d1f26' : '#ffffff');

  let y = 12;
  rounded(left, y, inner, headerHeight, 14, '#16285a');
  stats.header.forEach((line, i) => write(line, width / 2, y + 24 + i * 28, 15, '#ffffff', { max: inner - 16 }));
  y += headerHeight;

  for (const chart of stats.charts) {
    write(chart.caption, width / 2, y + 20, 15, ink, { bold: true });
    const top = y + 40;
    box(left, top, inner, 140, dark ? '#2b2e38' : '#eeeeee');
    const slot = inner / chart.bars.length;
    const highest = Math.max(20, ...chart.bars.map(b => b.value));    // same scale rule as Deck Log
    chart.bars.forEach((bar, i) => {
      const middle = left + slot * (i + 0.5);
      const tall = 88 * bar.value / highest;
      const color = chart.caption === 'Color' ? barColors[bar.label] || '#f87979' : '#f87979';
      box(middle - slot * 0.36, top + 112 - tall, slot * 0.72, tall, color);
      rounded(middle - 18, top - 6, 36, 18, 9, '#595959');
      write(String(bar.value), middle, top + 4, 13, '#ffffff');
      write(bar.label, middle, top + 126, 13, muted, { max: slot });
    });
    y += 196;
  }

  // Category counts on the left, "50 / 50 pcs" on the right.
  function section(counts, total, max, top) {
    counts.forEach((count, i) => {
      const row = top + i * 28;
      box(left + 8, row + 3, 3, 18, '#ffc107');
      const label = count.label + ' :';
      write(label, left + 18, row + 13, 15, ink, { bold: true, align: 'left' });
      const after = left + 28 + g.measureText(label).width;
      write(String(count.value), after, row + 13, 15, ink, { bold: true, align: 'left' });
    });
    const summary = (max > 0 ? `${total} / ${max}` : `${total}`) + ' pcs';
    write(summary, left + inner * 0.775, top + Math.max(40, counts.length * 28) / 2, 28, ink);
    return top + counts.length * 28;
  }

  y = section(stats.counts, stats.total, stats.max, y + 12);
  if (subRows) {
    box(left, y + 10, inner, 1, muted);
    section(stats.subCounts, stats.subTotal, stats.subMax, y + 24);
  }
  return canvas;
}
