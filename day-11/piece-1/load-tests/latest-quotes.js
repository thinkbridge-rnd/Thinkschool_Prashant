// Day 11 load test: GET /api/authors/latest-quotes/{slow|fixed} under constant load.
//
//   k6 run load-tests/latest-quotes.js                                       (the slow endpoint)
//   k6 run -e ENDPOINT=fixed -e LABEL=fixed-with-index load-tests/latest-quotes.js
//
// Options (all optional):
//   ENDPOINT  slow | fixed                   which endpoint to hit           (default slow)
//   LABEL     name for the results file      results/<LABEL>.json            (default slow-no-index)
//   VUS       virtual users (parallel users)                                 (default 10)
//   DURATION  how long to run                                                (default 30s)
//   BASE_URL  where the API runs                                             (default http://localhost:5235)

import http from 'k6/http';
import { check } from 'k6';

const LABEL = __ENV.LABEL || 'slow-no-index';
const BASE_URL = __ENV.BASE_URL || 'http://localhost:5235';
const ENDPOINT = __ENV.ENDPOINT || 'slow';
const URL = `${BASE_URL}/api/authors/latest-quotes/${ENDPOINT}`;

export const options = {
  vus: Number(__ENV.VUS || 5),          // 10 users...
  duration: __ENV.DURATION || '30s',     // ...each sending requests back-to-back for 30 seconds
  // Which statistics to calculate for every timing metric. p(50) = median, p(99) = the slow tail.
  summaryTrendStats: ['avg', 'min', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'],
};

export default function () {
  const res = http.get(URL);
  check(res, {
    'status is 200': (r) => r.status === 200,
    'has authors': (r) => r.body && r.body.length > 2,
  });
}

// Print a short, paste-ready summary and save the full numbers to results/<LABEL>.json.
export function handleSummary(data) {
  const d = data.metrics.http_req_duration.values;
  const reqs = data.metrics.http_reqs.values;
  const failed = data.metrics.http_req_failed.values.rate;
  const ms = (v) => `${v.toFixed(1)} ms`;

  const text = [
    '',
    `=== ${LABEL}  (${URL}, ${options.vus} VUs, ${options.duration}) ===`,
    `requests : ${reqs.count}  (${reqs.rate.toFixed(1)} req/s)   failed: ${(failed * 100).toFixed(2)}%`,
    `p50      : ${ms(d.med)}`,
    `p90      : ${ms(d['p(90)'])}`,
    `p99      : ${ms(d['p(99)'])}`,
    `avg/max  : ${ms(d.avg)} / ${ms(d.max)}`,
    '',
  ].join('\n');

  return {
    stdout: text,
    [`results/${LABEL}.json`]: JSON.stringify(
      {
        label: LABEL,
        url: URL,
        vus: options.vus,
        duration: options.duration,
        requests: reqs.count,
        requestsPerSecond: reqs.rate,
        failedRate: failed,
        p50: d.med,
        p90: d['p(90)'],
        p95: d['p(95)'],
        p99: d['p(99)'],
        avg: d.avg,
        min: d.min,
        max: d.max,
      },
      null,
      2,
    ),
  };
}
