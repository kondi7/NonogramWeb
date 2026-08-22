let username = null;
let playerId = null;
let lobbyId = null;
let socket = null;
let rows = 0, cols = 0;

let puzzlePoolCache = null;
let lobbyRefreshTimer = null;
let pendingPasswordLobby = null;
let selectedBrush = "cycle";
let amIHost = false;

const PAINT_STATE = { paint1: 1, paint2: 2, paint3: 3, paint4: 0 };

const MIN_SIZE = 3;
const MAX_SIZE = 20;

function randomSuffix() {
  return Math.floor(1000 + Math.random() * 9000);
}

const usernameScreen = document.getElementById("usernameScreen");
const lobbyScreen = document.getElementById("lobbyScreen");
const gameScreen = document.getElementById("gameScreen");

const usernameInput = document.getElementById("usernameInput");
const continueButton = document.getElementById("continueButton");
const usernameError = document.getElementById("usernameError");

const welcomeAs = document.getElementById("welcomeAs");
const refreshLobbiesButton = document.getElementById("refreshLobbiesButton");
const createLobbyButton = document.getElementById("createLobbyButton");
const lobbyListEl = document.getElementById("lobbyList");
const lobbyListEmpty = document.getElementById("lobbyListEmpty");
const lobbySearchInput = document.getElementById("lobbySearchInput");
const kickedNotice = document.getElementById("kickedNotice");

const lobbyTitle = document.getElementById("lobbyTitle");
const welcomeText = document.getElementById("welcomeText");
const leaveLobbyButton = document.getElementById("leaveLobbyButton");
const layoutEl = document.getElementById("layout");
const gridEl = document.getElementById("grid");
const rowCluesEl = document.getElementById("rowClues");
const colCluesEl = document.getElementById("colClues");
const statusEl = document.getElementById("status");
const resetButton = document.getElementById("resetButton");
const newNonogramButton = document.getElementById("newNonogramButton");
const newNonogramPanel = document.getElementById("newNonogramPanel");
const playersListEl = document.getElementById("playersList");
const brushOptionButtons = document.querySelectorAll(".brushOption");

const createLobbyModal = document.getElementById("createLobbyModal");
const newLobbyName = document.getElementById("newLobbyName");
const newLobbyPassword = document.getElementById("newLobbyPassword");
const createPuzzlePicker = document.getElementById("createPuzzlePicker");
const createLobbyError = document.getElementById("createLobbyError");
const cancelCreateLobby = document.getElementById("cancelCreateLobby");
const confirmCreateLobby = document.getElementById("confirmCreateLobby");

const passwordModal = document.getElementById("passwordModal");
const passwordModalLobbyName = document.getElementById("passwordModalLobbyName");
const joinPasswordInput = document.getElementById("joinPasswordInput");
const joinPasswordError = document.getElementById("joinPasswordError");
const cancelJoinPassword = document.getElementById("cancelJoinPassword");
const confirmJoinPassword = document.getElementById("confirmJoinPassword");

usernameInput.value = `User${randomSuffix()}`;

function showScreen(screen) {
  [usernameScreen, lobbyScreen, gameScreen].forEach(s => s.classList.toggle("hidden", s !== screen));
}

continueButton.addEventListener("click", enterLobbyBrowser);
usernameInput.addEventListener("keydown", (e) => { if (e.key === "Enter") enterLobbyBrowser(); });

function enterLobbyBrowser() {
  const name = usernameInput.value.trim();
  if (!name) {
    usernameError.textContent = "Please enter a username.";
    return;
  }
  username = name;
  welcomeAs.textContent = `Playing as ${username}`;
  kickedNotice.classList.add("hidden");
  showScreen(lobbyScreen);
  loadLobbies();
  startLobbyAutoRefresh();
}

refreshLobbiesButton.addEventListener("click", loadLobbies);
createLobbyButton.addEventListener("click", openCreateLobbyModal);

function startLobbyAutoRefresh() {
  stopLobbyAutoRefresh();
  lobbyRefreshTimer = setInterval(loadLobbies, 4000);
}

function stopLobbyAutoRefresh() {
  if (lobbyRefreshTimer) {
    clearInterval(lobbyRefreshTimer);
    lobbyRefreshTimer = null;
  }
}

let allLobbies = [];

async function loadLobbies() {
  let lobbies;
  try {
    const resp = await fetch("/api/lobbies");
    lobbies = await resp.json();
  } catch {
    return;
  }

  allLobbies = lobbies;
  renderLobbyList();
}

lobbySearchInput.addEventListener("input", renderLobbyList);

function renderLobbyList() {
  const query = lobbySearchInput.value.trim().toLowerCase();
  const lobbies = query
    ? allLobbies.filter(lobby => lobby.name.toLowerCase().includes(query))
    : allLobbies;

  lobbyListEl.innerHTML = "";
  lobbyListEmpty.classList.toggle("hidden", lobbies.length > 0);
  lobbyListEmpty.textContent = allLobbies.length === 0
    ? "No open lobbies yet — create one to get started."
    : `No lobbies match "${lobbySearchInput.value.trim()}".`;

  lobbies.forEach(lobby => {
    const card = document.createElement("div");
    card.className = "lobbyCard";

    const info = document.createElement("div");
    info.className = "lobbyCardInfo";

    const nameEl = document.createElement("div");
    nameEl.className = "lobbyCardName";
    nameEl.textContent = lobby.name;
    if (lobby.locked) {
      const lock = document.createElement("span");
      lock.className = "lockIcon";
      lock.textContent = "🔒";
      lock.title = "Password protected";
      nameEl.appendChild(lock);
    }

    const meta = document.createElement("div");
    meta.className = "lobbyCardMeta";
    meta.textContent = `${lobby.rows} × ${lobby.cols} — ${lobby.players} player${lobby.players === 1 ? "" : "s"}`;

    info.appendChild(nameEl);
    info.appendChild(meta);

    const joinBtn = document.createElement("button");
    joinBtn.className = "primary";
    joinBtn.textContent = "Join";
    joinBtn.addEventListener("click", () => {
      if (lobby.locked) {
        openPasswordModal(lobby);
      } else {
        attemptJoin(lobby.id, null);
      }
    });

    card.appendChild(info);
    card.appendChild(joinBtn);
    lobbyListEl.appendChild(card);
  });
}

function openCreateLobbyModal() {
  newLobbyName.value = `Lobby${randomSuffix()}`;
  newLobbyPassword.value = "";
  createLobbyError.textContent = "";
  renderPuzzlePicker(createPuzzlePicker);
  createLobbyModal.classList.remove("hidden");
}

cancelCreateLobby.addEventListener("click", () => createLobbyModal.classList.add("hidden"));

confirmCreateLobby.addEventListener("click", async () => {
  const name = newLobbyName.value.trim();
  const password = newLobbyPassword.value;
  const choice = getPuzzleChoice(createPuzzlePicker);

  if (!name) {
    createLobbyError.textContent = "Please enter a lobby name.";
    return;
  }
  if (!choice) {
    createLobbyError.textContent = "Please pick a puzzle.";
    return;
  }

  confirmCreateLobby.disabled = true;
  createLobbyError.textContent = "";

  try {
    const resp = await fetch("/api/lobbies", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        name,
        password: password || null,
        source: choice.source,
        puzzleId: choice.puzzleId ?? null,
        rows: choice.rows ?? null,
        cols: choice.cols ?? null
      })
    });
    const data = await resp.json();

    if (!resp.ok) {
      createLobbyError.textContent = data.error || "Could not create lobby.";
      return;
    }

    createLobbyModal.classList.add("hidden");
    await attemptJoin(data.lobbyId, password || null);
  } finally {
    confirmCreateLobby.disabled = false;
  }
});

function openPasswordModal(lobby) {
  pendingPasswordLobby = lobby;
  passwordModalLobbyName.textContent = `"${lobby.name}"`;
  joinPasswordInput.value = "";
  joinPasswordError.textContent = "";
  passwordModal.classList.remove("hidden");
  joinPasswordInput.focus();
}

cancelJoinPassword.addEventListener("click", () => {
  pendingPasswordLobby = null;
  passwordModal.classList.add("hidden");
});

confirmJoinPassword.addEventListener("click", async () => {
  if (!pendingPasswordLobby) return;
  const ok = await attemptJoin(pendingPasswordLobby.id, joinPasswordInput.value, joinPasswordError);
  if (ok) {
    passwordModal.classList.add("hidden");
    pendingPasswordLobby = null;
  }
});
joinPasswordInput.addEventListener("keydown", (e) => { if (e.key === "Enter") confirmJoinPassword.click(); });

async function attemptJoin(targetLobbyId, password, errorEl) {
  try {
    const resp = await fetch(`/api/lobbies/${targetLobbyId}/join`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ username, password })
    });
    const data = await resp.json();

    if (!resp.ok) {
      const message = data.error || "Could not join lobby.";
      if (errorEl) errorEl.textContent = message; else alert(message);
      return false;
    }

    playerId = data.playerId;
    lobbyId = data.lobbyId;

    const puzzleResp = await fetch(`/api/lobbies/${lobbyId}/puzzle`);
    const puzzleData = await puzzleResp.json();
    rows = puzzleData.rows;
    cols = puzzleData.cols;

    buildBoard(puzzleData.rowClues, puzzleData.colClues);
    hideNewNonogramPanel();

    lobbyTitle.textContent = data.lobbyName || "Nonogram";
    welcomeText.textContent = `Playing as ${username}`;

    stopLobbyAutoRefresh();
    showScreen(gameScreen);
    connectSocket();
    return true;
  } catch {
    const message = "Network error - could not join lobby.";
    if (errorEl) errorEl.textContent = message; else alert(message);
    return false;
  }
}

leaveLobbyButton.addEventListener("click", leaveLobby);
resetButton.addEventListener("click", () => {
  if (socket && socket.readyState === WebSocket.OPEN) {
    socket.send(JSON.stringify({ type: "reset" }));
  }
});
newNonogramButton.addEventListener("click", async () => {
  if (!amIHost) return;
  await ensureNewNonogramPanel();
  newNonogramPanel.classList.toggle("hidden");
});

function leaveLobby() {
  if (socket) {
    socket.onclose = null;
    socket.close();
    socket = null;
  }
  playerId = null;
  lobbyId = null;
  showScreen(lobbyScreen);
  loadLobbies();
  startLobbyAutoRefresh();
}

function buildBoard(rowClues, colClues) {
  layoutEl.classList.toggle("tallBoard", rows > 9);

  gridEl.style.gridTemplateColumns = `repeat(${cols}, 30px)`;
  gridEl.innerHTML = "";

  for (let i = 0; i < rows * cols; i++) {
    const cell = document.createElement("div");
    cell.className = "cell";
    cell.dataset.index = i;
    cell.addEventListener("click", () => onCellClick(i));
    gridEl.appendChild(cell);
  }

  rowCluesEl.innerHTML = "";
  rowClues.forEach(text => {
    const div = document.createElement("div");
    div.className = "clue";
    div.textContent = text;
    div.style.height = "30px";
    div.style.display = "flex";
    div.style.alignItems = "center";
    rowCluesEl.appendChild(div);
  });

  colCluesEl.innerHTML = "";
  colClues.forEach(text => {
    const div = document.createElement("div");
    div.className = "clue";
    div.textContent = text;
    div.style.width = "30px";
    div.style.whiteSpace = "pre-line";
    colCluesEl.appendChild(div);
  });
}

brushOptionButtons.forEach(btn => {
  btn.addEventListener("click", () => {
    selectedBrush = btn.dataset.brush;
    brushOptionButtons.forEach(b => b.classList.toggle("active", b === btn));
  });
});

function onCellClick(index) {
  if (!socket || socket.readyState !== WebSocket.OPEN) return;
  if (boardSolved) return;

  let predictedState;
  let paintState;

  if (selectedBrush === "cycle") {
    predictedState = ((currentCellStates[index] ?? 0) + 1) % 4;
  } else {
    paintState = PAINT_STATE[selectedBrush];
    predictedState = paintState;
  }

  currentCellStates[index] = predictedState;
  paintCell(gridEl.children[index], predictedState, false);

  if (selectedBrush === "cycle") {
    socket.send(JSON.stringify({ type: "click", index, action: "cycle" }));
  } else {
    socket.send(JSON.stringify({ type: "click", index, action: "paint", state: paintState }));
  }
}

function connectSocket() {
  const protocol = location.protocol === "https:" ? "wss:" : "ws:";
  socket = new WebSocket(`${protocol}//${location.host}/ws?lobbyId=${lobbyId}&playerId=${playerId}`);

  socket.onmessage = (event) => {
    const msg = JSON.parse(event.data);
    if (msg.type === "state") {
      renderState(msg.cellStates, msg.solved);
    } else if (msg.type === "cellUpdate") {
      applyCellUpdate(msg.index, msg.state, msg.solved);
      updatePlayerClicks(msg.username, msg.clicks);
    } else if (msg.type === "puzzle") {
      rows = msg.rows;
      cols = msg.cols;
      buildBoard(msg.rowClues, msg.colClues);
      hideNewNonogramPanel();
      renderState(msg.cellStates, msg.solved);
    } else if (msg.type === "players") {
      renderPlayers(msg.players);
    } else if (msg.type === "kicked") {
      socket.onclose = null;
      leaveLobby();
      kickedNotice.classList.remove("hidden");
      setTimeout(() => kickedNotice.classList.add("hidden"), 6000);
    }
  };

  socket.onclose = () => {
    statusEl.textContent = "Disconnected from server.";
  };
}

let currentCellStates = [];
let boardSolved = false;

function renderState(cellStates, solved) {
  currentCellStates = cellStates.slice();
  const cells = gridEl.children;
  for (let i = 0; i < cellStates.length; i++) {
    paintCell(cells[i], cellStates[i], solved);
  }
  applySolvedUi(solved);
}

function applyCellUpdate(index, state, solved) {
  currentCellStates[index] = state;

  if (solved) {
    for (let i = 0; i < currentCellStates.length; i++) {
      paintCell(gridEl.children[i], currentCellStates[i], true);
    }
  } else {
    paintCell(gridEl.children[index], state, false);
  }

  applySolvedUi(solved);
}

function paintCell(cell, state, solved) {
  if (!cell) return;

  if (solved) {
    cell.style.background = state === 1 ? "#2f9e57" : "#fffcf3";
  } else if (state === 1) {
    cell.style.background = "#201c16";
  } else if (state === 2) {
    cell.style.background = "#d1394f";
  } else if (state === 3) {
    cell.style.background = "#e0932b";
  } else {
    cell.style.background = "#fffcf3";
  }
}

function applySolvedUi(solved) {
  boardSolved = solved;
  statusEl.textContent = solved ? "Solved!" : "";
}

function hideNewNonogramPanel() {
  newNonogramPanel.classList.add("hidden");
}

function updateNewNonogramButton() {
  newNonogramButton.disabled = !amIHost;
  newNonogramButton.title = amIHost
    ? "Pick a different puzzle for everyone in this lobby"
    : "Only the host can start a new puzzle";
}

function renderPlayers(players) {
  playersListEl.innerHTML = "";
  const iAmHost = players.some(p => p.id === playerId && p.isHost);
  amIHost = iAmHost;
  updateNewNonogramButton();

  players.forEach(p => {
    const li = document.createElement("li");
    li.dataset.username = p.username;
    li.dataset.playerId = p.id;
    const isMe = p.id === playerId;
    if (isMe) li.classList.add("me");

    if (p.isHost) {
      const badge = document.createElement("span");
      badge.className = "hostBadge";
      badge.textContent = "HOST";
      li.appendChild(badge);
    }

    const label = document.createElement("span");
    label.className = "playerLabel";
    label.textContent = `${p.username}${isMe ? " (you)" : ""}`;
    li.appendChild(label);

    const clicksEl = document.createElement("span");
    clicksEl.className = "playerClicks";
    clicksEl.textContent = p.clicks;
    clicksEl.title = `${p.clicks} click${p.clicks === 1 ? "" : "s"}`;
    li.appendChild(clicksEl);

    if (iAmHost && !isMe) {
      const kickBtn = document.createElement("button");
      kickBtn.type = "button";
      kickBtn.className = "kickButton secondary";
      kickBtn.textContent = "Kick";
      kickBtn.title = `Remove ${p.username} from the lobby`;
      kickBtn.addEventListener("click", () => {
        if (socket && socket.readyState === WebSocket.OPEN) {
          socket.send(JSON.stringify({ type: "kick", targetId: p.id }));
        }
      });
      li.appendChild(kickBtn);
    }

    playersListEl.appendChild(li);
  });
}

function updatePlayerClicks(forUsername, clicks) {
  const li = playersListEl.querySelector(`li[data-username="${CSS.escape(forUsername)}"]`);
  if (!li) return;
  const clicksEl = li.querySelector(".playerClicks");
  if (clicksEl) {
    clicksEl.textContent = clicks;
    clicksEl.title = `${clicks} click${clicks === 1 ? "" : "s"}`;
  }
}

let newNonogramWired = false;

async function ensureNewNonogramPanel() {
  if (newNonogramWired) return;
  newNonogramWired = true;

  await renderPuzzlePicker(newNonogramPanel);

  const newNonogramErrorEl = document.createElement("div");
  newNonogramErrorEl.className = "error";

  const startButton = document.createElement("button");
  startButton.className = "primary";
  startButton.style.marginTop = "12px";
  startButton.textContent = "Start This Puzzle";
  startButton.addEventListener("click", async () => {
    const choice = getPuzzleChoice(newNonogramPanel);
    if (!choice) return;
    startButton.disabled = true;
    try {
      await startNewPuzzle(choice, newNonogramErrorEl);
    } finally {
      startButton.disabled = false;
    }
  });

  newNonogramPanel.appendChild(startButton);
  newNonogramPanel.appendChild(newNonogramErrorEl);
}

async function startNewPuzzle(choice, errorEl) {
  const resp = await fetch(`/api/lobbies/${lobbyId}/newpuzzle`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({
      source: choice.source,
      puzzleId: choice.puzzleId ?? null,
      rows: choice.rows ?? null,
      cols: choice.cols ?? null,
      playerId
    })
  });

  if (!resp.ok) {
    const data = await resp.json().catch(() => ({}));
    if (errorEl) errorEl.textContent = data.error || "Could not start that puzzle.";
    return;
  }

  if (errorEl) errorEl.textContent = "";
}

async function getPuzzlePool() {
  if (puzzlePoolCache) return puzzlePoolCache;
  const resp = await fetch("/api/puzzles");
  puzzlePoolCache = await resp.json();
  return puzzlePoolCache;
}

async function renderPuzzlePicker(container) {
  container.innerHTML = "";
  container.dataset.activeTab = "pool";
  container.dataset.selectedPuzzleId = "";

  const tabs = document.createElement("div");
  tabs.className = "puzzleTabs";

  const poolTabBtn = document.createElement("button");
  poolTabBtn.type = "button";
  poolTabBtn.className = "puzzleTab active";
  poolTabBtn.textContent = "From the pool";
  poolTabBtn.dataset.tab = "pool";

  const randomTabBtn = document.createElement("button");
  randomTabBtn.type = "button";
  randomTabBtn.className = "puzzleTab";
  randomTabBtn.textContent = "Generate random puzzle";
  randomTabBtn.dataset.tab = "random";

  tabs.appendChild(poolTabBtn);
  tabs.appendChild(randomTabBtn);

  const poolPanel = document.createElement("div");
  poolPanel.className = "puzzleGrid";
  poolPanel.dataset.panel = "pool";

  const randomPanel = document.createElement("div");
  randomPanel.className = "randomPanel hidden";
  randomPanel.dataset.panel = "random";

  const rowsLabel = document.createElement("label");
  rowsLabel.textContent = "Rows ";
  const rowsInput = document.createElement("input");
  rowsInput.type = "number";
  rowsInput.className = "randRows";
  rowsInput.value = "10";
  rowsInput.min = String(MIN_SIZE);
  rowsInput.max = String(MAX_SIZE);
  rowsLabel.appendChild(rowsInput);

  const colsLabel = document.createElement("label");
  colsLabel.textContent = "Cols ";
  const colsInput = document.createElement("input");
  colsInput.type = "number";
  colsInput.className = "randCols";
  colsInput.value = "10";
  colsInput.min = String(MIN_SIZE);
  colsInput.max = String(MAX_SIZE);
  colsLabel.appendChild(colsInput);

  const hint = document.createElement("span");
  hint.className = "sizeHint";
  hint.textContent = `${MIN_SIZE}–${MAX_SIZE} per side`;

  randomPanel.appendChild(rowsLabel);
  randomPanel.appendChild(colsLabel);
  randomPanel.appendChild(hint);

  container.appendChild(tabs);
  container.appendChild(poolPanel);
  container.appendChild(randomPanel);

  [poolTabBtn, randomTabBtn].forEach(btn => {
    btn.addEventListener("click", () => {
      container.dataset.activeTab = btn.dataset.tab;
      [poolTabBtn, randomTabBtn].forEach(b => b.classList.toggle("active", b === btn));
      poolPanel.classList.toggle("hidden", btn.dataset.tab !== "pool");
      randomPanel.classList.toggle("hidden", btn.dataset.tab !== "random");
    });
  });

  const puzzles = await getPuzzlePool();
  puzzles.forEach((p, i) => {
    const card = document.createElement("div");
    card.className = "puzzleCard" + (i === 0 ? " selected" : "");
    card.dataset.id = p.id;

    const nameEl = document.createElement("div");
    nameEl.className = "puzzleCardName";
    nameEl.textContent = p.name;

    const sizeEl = document.createElement("div");
    sizeEl.className = "puzzleCardSize";
    sizeEl.textContent = `${p.rows} × ${p.cols}`;

    card.appendChild(nameEl);
    card.appendChild(sizeEl);

    card.addEventListener("click", () => {
      poolPanel.querySelectorAll(".puzzleCard").forEach(c => c.classList.remove("selected"));
      card.classList.add("selected");
      container.dataset.selectedPuzzleId = p.id;
    });

    poolPanel.appendChild(card);
  });

  if (puzzles.length > 0) {
    container.dataset.selectedPuzzleId = puzzles[0].id;
  }
}

function getPuzzleChoice(container) {
  const tab = container.dataset.activeTab;
  if (tab === "pool") {
    const id = container.dataset.selectedPuzzleId;
    if (!id) return null;
    return { source: "pool", puzzleId: id };
  }

  const rowsVal = parseInt(container.querySelector(".randRows").value, 10);
  const colsVal = parseInt(container.querySelector(".randCols").value, 10);
  if (!Number.isFinite(rowsVal) || !Number.isFinite(colsVal)) return null;
  return { source: "random", rows: rowsVal, cols: colsVal };
}
