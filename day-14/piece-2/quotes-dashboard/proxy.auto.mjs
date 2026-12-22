// Dev-server proxy that finds whichever Quotes API is running, so `npm start`
// works with any task's API without editing files.
//
// When `ng serve` starts, it probes the known ports and forwards /api to the
// first one that answers. Override with an env var, e.g. in PowerShell:
//   $env:QUOTES_API_PORT = '5159'; npm start
//
// Start the API BEFORE `npm start`: the port is chosen once, at startup.

const candidates = [
  { port: 5235, name: 'Week-1 Quotes API (days 1-7)' },
  { port: 5159, name: 'day-11/Task-2 or day-12 Quotes API' },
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
const target = `http://localhost:${picked?.port ?? 5235}`;

if (picked) {
  console.log(`\n[proxy] /api -> ${target}  (${picked.name})\n`);
} else {
  console.warn(
    `\n[proxy] No Quotes API found on ports ${candidates.map((c) => c.port).join(', ')}.` +
      `\n[proxy] Defaulting to ${target}. Start an API, then restart npm start.\n`,
  );
}

// POST /api/quotes needs a bearer token with the quotes.write scope (Policies.CanEditQuotes).
// The app itself has no sign-in, so the dev proxy attaches one when QUOTES_API_TOKEN is set:
//   $r = Invoke-RestMethod -Method Post http://localhost:5235/api/auth/login `
//          -ContentType application/json -Body '{"email":"<seed email>","password":"<seed password>"}'
//   $env:QUOTES_API_TOKEN = $r.access_token; npm start
// The token never reaches the browser. It expires (Jwt:AccessTokenLifetime, 30 min in Development):
// after that the form shows the API's 401; log in again and restart npm start.
const token = process.env.QUOTES_API_TOKEN?.trim();
console.log(
  token
    ? '[proxy] QUOTES_API_TOKEN set: /api requests carry Authorization: Bearer <token>.\n'
    : '[proxy] No QUOTES_API_TOKEN: reading works, creating a quote will get 401 from the API.\n',
);

export default {
  '/api': {
    target,
    secure: false,
    changeOrigin: true,
    ...(token ? { headers: { Authorization: `Bearer ${token}` } } : {}),
  },
};
