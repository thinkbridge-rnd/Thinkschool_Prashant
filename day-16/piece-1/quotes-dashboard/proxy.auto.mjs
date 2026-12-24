// Dev-server proxy that finds whichever Quotes API is running, so `npm start`
// works with any task's API without editing files.
//
// When `ng serve` starts, it probes the known ports and forwards /api to the
// first one that answers. Override with an env var, e.g. in PowerShell:
//   $env:QUOTES_API_PORT = '5159'; npm start
//
// Start the API BEFORE `npm start`: the port is chosen once, at startup.

// Day 16 uses the QuotesDay11Task2 database, served by the API on 5159, so it is probed first and is also the default.
const DEFAULT_PORT = 5159;
const candidates = [
  { port: DEFAULT_PORT, name: 'day-11/Task-2 Quotes API' },
  { port: 5235, name: 'day-5/piece-6 Quotes API (paged list)' },
  { port: 5158, name: 'day-11/Task-1 Quotes API' },
];

async function isListening(port) {
  try {
    // Any HTTP answer (200, 401, 404...) means a server is listening there.
    await fetch(`http://localhost:${port}/api/quotes?page=1&size=1`, {
      signal: AbortSignal.timeout(1500),
    });
    return true;
  } catch {
    return false;
  }
}

async function pickTarget() {
  const forced = process.env.QUOTES_API_PORT;
  if (forced) {
    return { port: Number(forced), name: 'QUOTES_API_PORT override' };
  }
  for (const candidate of candidates) {
    if (await isListening(candidate.port)) {
      return candidate;
    }
  }
  return null;
}

const picked = await pickTarget();
const target = `http://localhost:${picked?.port ?? DEFAULT_PORT}`;

if (picked) {
  console.log(`\n[proxy] /api -> ${target}  (${picked.name})\n`);
} else {
  console.warn(
    `\n[proxy] No Quotes API found on ports ${candidates.map((c) => c.port).join(', ')}.` +
      `\n[proxy] Defaulting to ${target}. Start an API, then restart npm start.\n`,
  );
}

// No Authorization header here (day-14 added one from QUOTES_API_TOKEN). The app signs in itself now, and
// a proxy header would replace the signed-in user's token, so every request would run as the wrong user.
export default {
  '/api': {
    target,
    secure: false,
    changeOrigin: true,
  },
};
