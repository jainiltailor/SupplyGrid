// Load test for SupplyGrid: can 95% of stock checks finish in under 200 ms? (docs/PROJECT_BRIEF.md)
// Run it with loadtest/run.ps1, which starts the app and passes the tokens below.
import http from 'k6/http';
import { check } from 'k6';
import { textSummary } from 'https://jslib.k6.io/k6-summary/0.1.0/index.js';

const BASE_URL = __ENV.BASE_URL || 'http://api:8080';
const PRODUCTS = 50;
const WAREHOUSES = ['NTH', 'MID', 'STH'];

// The website checks stock far more often than it reserves, so the main load is stock checks,
// with a steady stream of reservations and releases changing the same rows underneath.
export const options = {
  scenarios: {
    stock_checks: {
      executor: 'constant-arrival-rate',
      exec: 'checkStock',
      rate: Number(__ENV.STOCK_CHECKS_PER_SECOND || 200),
      timeUnit: '1s',
      duration: __ENV.DURATION || '2m',
      preAllocatedVUs: 50,
      maxVUs: 400,
    },
    reservations: {
      executor: 'constant-arrival-rate',
      exec: 'reserveAndRelease',
      rate: Number(__ENV.RESERVATIONS_PER_SECOND || 20),
      timeUnit: '1s',
      duration: __ENV.DURATION || '2m',
      preAllocatedVUs: 10,
      maxVUs: 100,
    },
  },
  thresholds: {
    // The target from the project brief.
    'http_req_duration{scenario:stock_checks}': ['p(95)<200'],
    'http_req_failed{scenario:stock_checks}': ['rate<0.01'],
    'http_req_failed{scenario:reservations}': ['rate<0.01'],
  },
  summaryTrendStats: ['avg', 'min', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'],
};

function headers(token) {
  return { headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' } };
}

// Creates products with plenty of stock in every warehouse, so reservations never run out.
export function setup() {
  const run = Date.now().toString(36).toUpperCase();
  const products = [];
  for (let i = 0; i < PRODUCTS; i++) {
    const code = `LT-${run}-${i}`;
    const created = http.post(`${BASE_URL}/products`,
      JSON.stringify({ code, name: `Load test product ${i}`, price: 9.99 }), headers(__ENV.MANAGER_TOKEN));
    if (created.status !== 201) throw new Error(`Creating ${code} returned ${created.status}: ${created.body}`);
    for (const warehouse of WAREHOUSES) {
      const received = http.post(`${BASE_URL}/warehouses/${warehouse}/stock`,
        JSON.stringify({ productCode: code, quantity: 100000 }), headers(__ENV.STAFF_TOKEN));
      if (received.status !== 200) throw new Error(`Receiving ${code} into ${warehouse} returned ${received.status}`);
    }
    products.push({ id: created.json('id'), code });
  }
  return { products };
}

function pick(list) {
  return list[Math.floor(Math.random() * list.length)];
}

export function checkStock(data) {
  const product = pick(data.products);
  const response = http.get(`${BASE_URL}/products/${product.id}/stock`,
    Object.assign(headers(__ENV.WEBSITE_TOKEN), { tags: { name: 'GET /products/{id}/stock' } }));
  check(response, { 'stock check is 200': (r) => r.status === 200 });
}

export function reserveAndRelease(data) {
  const product = pick(data.products);
  const reserved = http.post(`${BASE_URL}/reservations`,
    JSON.stringify({ warehouseCode: pick(WAREHOUSES), productCode: product.code, quantity: 1 }),
    Object.assign(headers(__ENV.WEBSITE_TOKEN), { tags: { name: 'POST /reservations' } }));
  if (!check(reserved, { 'reservation is 201': (r) => r.status === 201 })) return;
  const released = http.post(`${BASE_URL}/reservations/${reserved.json('id')}/release`, null,
    Object.assign(headers(__ENV.WEBSITE_TOKEN), { tags: { name: 'POST /reservations/{id}/release' } }));
  check(released, { 'release is 200': (r) => r.status === 200 });
}

export function handleSummary(data) {
  return {
    stdout: textSummary(data, { indent: ' ', enableColors: false }),
    '/results/summary.json': JSON.stringify(data, null, 2),
  };
}
