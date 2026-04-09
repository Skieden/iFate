const refreshIntervalMs = 10000;

async function refreshDashboard() {
  try {
    const response = await fetch('/api/presence/dashboard', { cache: 'no-store' });
    if (!response.ok) {
      throw new Error(`Dashboard request failed with ${response.status}`);
    }

    const payload = await response.json();
    renderSummary(payload);
    renderZones(payload.zones || []);
    renderClients(payload.clients || []);
    setRefreshState(`Last refresh ${formatClock(payload.generatedUtc)} UTC`);
    setThresholdState(`Active threshold ${payload.activeThresholdSeconds}s`);
  } catch (error) {
    setRefreshState(error instanceof Error ? error.message : 'Dashboard refresh failed.');
  }
}

function renderSummary(payload) {
  document.getElementById('activeCount').textContent = payload.activeCount ?? 0;
  document.getElementById('zoneCount').textContent = payload.activeZoneCount ?? 0;
  document.getElementById('worldCount').textContent = payload.activeWorldCount ?? 0;
  document.getElementById('knownCount').textContent = payload.knownClientCount ?? 0;
  document.getElementById('zoneMeta').textContent = `${payload.activeZoneCount ?? 0} active zone(s)`;
  document.getElementById('clientMeta').textContent = `${payload.activeCount ?? 0} active heartbeat(s)`;
}

function renderZones(zones) {
  const container = document.getElementById('zoneGrid');
  container.replaceChildren();
  if (!zones.length) {
    container.appendChild(buildEmptyCard('No active zones yet.', 'Once clients start publishing heartbeats, their current zones will appear here.'));
    return;
  }

  for (const zone of zones) {
    const card = document.createElement('article');
    card.className = 'zone-card';

    const titleRow = document.createElement('div');
    titleRow.className = 'zone-card-head';

    const title = document.createElement('h3');
    title.textContent = zone.zoneName || `Territory ${zone.territoryTypeRowId}`;
    titleRow.appendChild(title);

    const count = document.createElement('span');
    count.className = 'zone-count';
    count.textContent = `${zone.activeCount} active`;
    titleRow.appendChild(count);

    card.appendChild(titleRow);

    const territory = document.createElement('p');
    territory.className = 'zone-meta';
    territory.textContent = `Territory ${zone.territoryTypeRowId}`;
    card.appendChild(territory);

    const worldRow = document.createElement('div');
    worldRow.className = 'chip-row';
    for (const world of zone.worlds || []) {
      const chip = document.createElement('span');
      chip.className = 'chip';
      chip.textContent = world;
      worldRow.appendChild(chip);
    }
    card.appendChild(worldRow);
    container.appendChild(card);
  }
}

function renderClients(clients) {
  const body = document.getElementById('clientRows');
  body.replaceChildren();
  if (!clients.length) {
    const row = document.createElement('tr');
    const cell = document.createElement('td');
    cell.colSpan = 7;
    cell.className = 'empty-state';
    cell.textContent = 'No active heartbeats yet.';
    row.appendChild(cell);
    body.appendChild(row);
    return;
  }

  for (const client of clients) {
    const row = document.createElement('tr');
    row.appendChild(buildCell(client.shortClientId || (client.clientId || '').slice(0, 8)));
    row.appendChild(buildCell(client.worldName || `World ${client.worldId}`));
    row.appendChild(buildCell(renderZoneLabel(client)));
    row.appendChild(buildCell(renderMapLabel(client)));
    row.appendChild(buildCell(renderStatusLabel(client), 'status-cell'));
    row.appendChild(buildCell(client.fateName || 'None'));
    row.appendChild(buildCell(formatAge(client.lastSeenUtc)));
    body.appendChild(row);
  }
}

function renderZoneLabel(client) {
  const zone = client.zoneName || `Territory ${client.territoryTypeRowId}`;
  const instance = Number.isFinite(client.instance) && client.instance > 0 ? ` | I${client.instance}` : '';
  return `${zone}${instance}`;
}

function renderMapLabel(client) {
  const mapBits = [];
  if (client.mapX !== null && client.mapX !== undefined && client.mapY !== null && client.mapY !== undefined) {
    mapBits.push(`M ${Number(client.mapX).toFixed(1)}, ${Number(client.mapY).toFixed(1)}`);
  }
  if (client.positionX !== null && client.positionX !== undefined && client.positionZ !== null && client.positionZ !== undefined) {
    const y = client.positionY !== null && client.positionY !== undefined ? Number(client.positionY).toFixed(1) : '0.0';
    mapBits.push(`W ${Number(client.positionX).toFixed(1)}, ${y}, ${Number(client.positionZ).toFixed(1)}`);
  }
  return mapBits.length ? mapBits.join('  |  ') : 'Zone only';
}

function renderStatusLabel(client) {
  const primary = client.statusLabel || 'Unknown';
  const secondary = client.statusDetail ? ` - ${client.statusDetail}` : '';
  return `${primary}${secondary}`;
}

function buildCell(text, className) {
  const cell = document.createElement('td');
  if (className) {
    cell.className = className;
  }
  cell.textContent = text;
  return cell;
}

function buildEmptyCard(title, detail) {
  const card = document.createElement('article');
  card.className = 'zone-card empty-zone-card';
  const heading = document.createElement('h3');
  heading.textContent = title;
  const description = document.createElement('p');
  description.className = 'zone-meta';
  description.textContent = detail;
  card.appendChild(heading);
  card.appendChild(description);
  return card;
}

function formatAge(timestamp) {
  const deltaMs = Date.now() - Date.parse(timestamp);
  const deltaSeconds = Math.max(0, Math.round(deltaMs / 1000));
  if (deltaSeconds < 60) {
    return `${deltaSeconds}s ago`;
  }

  const deltaMinutes = Math.round(deltaSeconds / 60);
  if (deltaMinutes < 60) {
    return `${deltaMinutes}m ago`;
  }

  const deltaHours = Math.round(deltaMinutes / 60);
  return `${deltaHours}h ago`;
}

function formatClock(timestamp) {
  const date = new Date(timestamp);
  return date.toISOString().replace('T', ' ').slice(0, 19);
}

function setRefreshState(text) {
  document.getElementById('refreshState').textContent = text;
}

function setThresholdState(text) {
  document.getElementById('thresholdState').textContent = text;
}

refreshDashboard();
setInterval(refreshDashboard, refreshIntervalMs);