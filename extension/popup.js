const name = document.getElementById('name');
const status = document.getElementById('status');

name.value = (await chrome.storage.local.get('label')).label || '';
name.addEventListener('input', () => chrome.storage.local.set({ label: name.value.trim() }));
name.addEventListener('keydown', (e) => { if (e.key === 'Enter') window.close(); });

const { installed, appConnected } = await chrome.runtime.sendMessage({ type: 'status' });
status.textContent = appConnected ? 'Connected to Everytab.'
  : installed ? 'Everytab is not running. Start it from Windows.'
  : 'Not set up yet. Right-click the Everytab tray icon and choose "Set up Chrome".';
