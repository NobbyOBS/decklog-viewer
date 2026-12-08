// Draws a whole deck as one picture: every card with its number of copies, grouped by section,
// as large as will fit the width and height given (the size of the browser source).
async function drawDeckList(deck, width, height, dark) {
  const pad = 14, gap = 6, titleHeight = 40, headingHeight = 24, ratio = 88 / 63;
  const images = await Promise.all(deck.cards.map(card => new Promise(resolve => {
    const img = new Image();
    img.onload = () => resolve(img);
    img.onerror = () => resolve(null);          // not downloaded: its name is drawn instead
    img.src = `/img/${deck.folder}/${card.idx}?v=${encodeURIComponent(card.file)}`;
  })));

  const sections = [];
  deck.cards.forEach((card, i) => {
    let section = sections.find(s => s.name === card.section);
    if (!section) sections.push(section = { name: card.section, cards: [], copies: 0 });
    section.cards.push({ card, image: images[i] });
    section.copies += card.count;
  });

  // Fewest columns (so the biggest cards) that still fit the height.
  const fit = columns => {
    const cardWidth = (width - 2 * pad - (columns - 1) * gap) / columns;
    const total = sections.reduce((sum, s) =>
      sum + headingHeight + Math.ceil(s.cards.length / columns) * (cardWidth * ratio + gap), 2 * pad + titleHeight);
    return { columns, cardWidth, total };
  };
  let layout = fit(3);
  for (let columns = 4; layout.total > height && columns <= 30; columns++) layout = fit(columns);
  const { columns, cardWidth } = layout, cardHeight = cardWidth * ratio;

  const canvas = document.createElement('canvas');
  canvas.width = width;
  canvas.height = Math.ceil(layout.total);
  const g = canvas.getContext('2d');
  const ink = dark ? '#e8e8ea' : '#222222';
  const box = (x, y, w, h, radius, color) => {
    g.fillStyle = color;
    g.beginPath();
    g.roundRect(x, y, w, h, radius);
    g.fill();
  };
  const write = (text, x, y, size, color, align, max, bold) => {
    g.font = `${bold ? '600 ' : ''}${size}px "Segoe UI", sans-serif`;
    g.fillStyle = color;
    g.textAlign = align;
    g.textBaseline = 'middle';
    g.fillText(text, x, y, max);
  };

  box(0, 0, canvas.width, canvas.height, 18, dark ? '#1d1f26' : '#ffffff');
  box(pad, pad, width - 2 * pad, titleHeight - 8, 10, '#16285a');
  write(deck.title || deck.code, width / 2, pad + (titleHeight - 8) / 2, 18, '#ffffff', 'center', width - 4 * pad, true);

  let y = pad + titleHeight;
  for (const section of sections) {
    write(`${section.name} (${section.copies})`, pad, y + headingHeight / 2, 14, ink, 'left', width - 2 * pad, true);
    y += headingHeight;
    section.cards.forEach(({ card, image }, i) => {
      const x = pad + (i % columns) * (cardWidth + gap);
      const top = y + Math.floor(i / columns) * (cardHeight + gap);
      if (image) {
        // Keep the picture's own shape: some cards are landscape.
        const scale = Math.min(cardWidth / image.naturalWidth, cardHeight / image.naturalHeight);
        const w = image.naturalWidth * scale, h = image.naturalHeight * scale;
        g.drawImage(image, x + (cardWidth - w) / 2, top + (cardHeight - h) / 2, w, h);
      } else {
        box(x, top, cardWidth, cardHeight, 4, '#8c8c8c');
        write(card.name, x + cardWidth / 2, top + cardHeight / 2, 11, '#ffffff', 'center', cardWidth - 4);
      }
      const size = Math.max(11, Math.min(22, cardWidth / 5));
      const badge = size * 2;
      box(x + cardWidth - badge - 2, top + cardHeight - size - 8, badge, size + 6, 4, 'rgba(0,0,0,.85)');
      write(`×${card.count}`, x + cardWidth - badge / 2 - 2, top + cardHeight - size / 2 - 5, size, '#ffffff', 'center', badge, true);
    });
    y += Math.ceil(section.cards.length / columns) * (cardHeight + gap);
  }
  return canvas;
}
