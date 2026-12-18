import http from 'k6/http';
import { check } from 'k6';

// Run:  k6 run load-test.js
// Another address:  k6 run -e BASE_URL=http://localhost:5199 load-test.js
const BASE_URL = __ENV.BASE_URL || 'http://localhost:5158';

// Percentiles are taken from SUCCESSFUL (200) responses only. A failed request often returns in a
// few ms (e.g. SQL Server unreachable), and mixing those in makes p50 look fast when nothing worked.
const OK_DURATION = 'http_req_duration{expected_response:true}';
const MAX_FAILED_RATE = 0.01; // more than 1% failures = the run measured errors, not the endpoint

export const options = {
    vus: 5,
    // Long enough for a few hundred requests: with only a handful, p99 is just the slowest one.
    duration: '1m',
    summaryTrendStats: ['avg', 'min', 'max', 'p(50)', 'p(95)', 'p(99)'],
    thresholds: {
        [OK_DURATION]: ['p(99)>=0'],               // makes sure the sub-metric is collected
        http_req_failed: [`rate<${MAX_FAILED_RATE}`],
    },
};

let failuresLogged = 0;

// Mixed traffic, like real users: most requests ask for a few authors, a few ask for all of them.
// Every request is still N+1 (1 + count queries), so the big ones form the slow tail (P99).
const SMALL_COUNT = 25;   // 26 queries
const LARGE_COUNT = 200;  // 201 queries
const LARGE_SHARE = 0.05; // 1 request in 20

export default function () {
    const count = Math.random() < LARGE_SHARE ? LARGE_COUNT : SMALL_COUNT;
    const response = http.get(
        `${BASE_URL}/api/quotes/slow-quotes?count=${count}`,
        { timeout: '60s', tags: { size: count === LARGE_COUNT ? 'large' : 'small' } });

    // Log only the first few failures, not hundreds of lines.
    if (response.status !== 200 && failuresLogged < 3) {
        failuresLogged++;
        console.log(`Request failed: status ${response.status} ${response.error || ''}`);
    }

    check(response, {
        'status is 200': (r) => r.status === 200
    });
}

export function handleSummary(data) {
    const ok = data.metrics[OK_DURATION];
    const failed = data.metrics.http_req_failed.values;
    const total = data.metrics.http_reqs.values.count;
    const failedCount = Math.round(failed.rate * total);

    const fmt = (ms) => (ms >= 1000 ? `${(ms / 1000).toFixed(2)} s` : `${ms.toFixed(2)} ms`);

    let out = '\n';
    out += `Requests: ${total}  |  OK: ${total - failedCount}  |  Failed: ${failedCount} (${(failed.rate * 100).toFixed(1)}%)\n\n`;

    if (!ok || total - failedCount === 0) {
        out += 'No successful requests: there are no latencies to report. Check the API console for the error.\n';
    } else {
        const v = ok.values;
        out += '| Metric | Value |\n';
        out += '|--------|-------|\n';
        out += `| P50 | ${fmt(v['p(50)'])} |\n`;
        out += `| P95 | ${fmt(v['p(95)'])} |\n`;
        out += `| P99 | ${fmt(v['p(99)'])} |\n`;
        out += `| Avg | ${fmt(v.avg)} |\n`;
        out += `| Min | ${fmt(v.min)} |\n`;
        out += `| Max | ${fmt(v.max)} |\n`;
    }

    if (failed.rate >= MAX_FAILED_RATE) {
        out += `\nINVALID RUN: ${(failed.rate * 100).toFixed(1)}% of requests failed (limit ${MAX_FAILED_RATE * 100}%).\n`;
        out += 'These numbers do not describe the endpoint. Fix the errors (see the API console) and run again.\n';
    }

    return { stdout: out + '\n' };
}
