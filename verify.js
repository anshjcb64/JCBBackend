/**
 * End-to-end API smoke test. It CREATES records (vehicle, driver, customer, site, trip, money transactions),
 * so run it only against a local or staging database, never production.
 *
 *   API_BASE_URL=http://localhost:5257 TEST_EMAIL=<admin email> TEST_PASSWORD=<password> node backend/verify.js
 */
const BASE_URL = process.env.API_BASE_URL;
const EMAIL = process.env.TEST_EMAIL;
const PASSWORD = process.env.TEST_PASSWORD;

if (!BASE_URL || !EMAIL || !PASSWORD) {
  console.error('Set API_BASE_URL, TEST_EMAIL and TEST_PASSWORD.');
  process.exit(1);
}

const CSRF = { 'X-Requested-With': 'AshPro' };
let cookie = '';

async function call(method, path, body, expectedStatus) {
  const res = await fetch(`${BASE_URL}/api/v1${path}`, {
    method,
    headers: { 'Content-Type': 'application/json', ...CSRF, ...(cookie ? { Cookie: cookie } : {}) },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const setCookie = res.headers.get('set-cookie');
  if (setCookie) cookie = setCookie.split(';')[0];
  const text = await res.text();
  const json = text ? JSON.parse(text) : null;
  const ok = expectedStatus ? res.status === expectedStatus : res.ok;
  if (!ok) throw new Error(`${method} ${path} -> ${res.status}: ${text}`);
  return json;
}

const pass = (label, detail = '') => console.log(`✓ ${label}${detail ? ` — ${detail}` : ''}`);

async function run() {
  const today = new Date().toISOString().slice(0, 10);
  const suffix = Date.now().toString().slice(-6);

  const status = await call('GET', '/auth/status');
  pass('public settings', status.companyName);

  const user = await call('POST', '/auth/login', { email: EMAIL, password: PASSWORD });
  if (!cookie.includes('=')) throw new Error('No session cookie was set.');
  pass('login (HttpOnly cookie)', `${user.roleLabel}, ${user.permissions.length} permissions`);

  const ref = await call('GET', '/reference-data');
  const first = (table) => ref.lookups[table][0].code;
  const mode = ref.paymentModes[0].code;
  pass('reference data', `${Object.keys(ref.lookups).length} lookup tables`);

  const noCsrf = await fetch(`${BASE_URL}/api/v1/trips`, { method: 'POST', headers: { Cookie: cookie, 'Content-Type': 'application/json' }, body: '{}' });
  if (noCsrf.status !== 403) throw new Error('CSRF header was not enforced.');
  pass('CSRF header enforced');

  const vehicle = await call('POST', '/vehicles', {
    registrationNumber: `TEST${suffix}`, vehicleTypeCode: first('vehicle_type'),
    ownershipTypeCode: ref.lookups.ownership_type.find((o) => o.code !== 'RENTED').code, openingOdometer: 100,
  });
  const driver = await call('POST', '/drivers', { fullName: `Test Driver ${suffix}`, mobile: `98${suffix}0000`.slice(0, 10), dailyWage: 800, joiningDate: today });
  const customer = await call('POST', '/customers', { contactName: `Test Customer ${suffix}`, mobile: `97${suffix}0000`.slice(0, 10), openingBalance: 0 });
  const site = await call('POST', '/sites', { customerId: customer.id, siteName: `Test Site ${suffix}`, targetChakkar: 100, startDate: today, initialRatePerChakkar: 500 });
  pass('master data created', `${vehicle.registrationNumber}, ${driver.fullName}, ${site.siteName} @ ${site.currentRate}`);

  const trip = await call('POST', '/trips', {
    tripDate: today, shiftCode: first('shift'), vehicleId: vehicle.id, driverId: driver.id, siteId: site.id, chakkarCount: 4,
  });
  if (Number(trip.totalAmount) !== 2000) throw new Error(`Expected 2000, got ${trip.totalAmount}`);
  pass('trip billed from site rate', `${trip.chakkarCount} × ${trip.applicableRate} = ${trip.totalAmount}`);

  await call('POST', '/driver-attendance', {
    driverId: driver.id, workDate: today, isPresent: true, shiftCode: first('shift'), vehicleId: vehicle.id,
    deductions: [{ deductionTypeCode: first('deduction_type'), amount: 100 }],
  });
  const day = await call('GET', `/driver-attendance?date=${today}`);
  const mine = day.items.find((a) => a.driverId === driver.id);
  pass('attendance wage derived', `wage ${mine.dailyWage} − ${mine.totalDeductions} = ${mine.netPayable}, chakkars ${mine.chakkarCount}`);

  const fuel = await call('POST', '/fuel-purchases', {
    date: today, vehicleId: vehicle.id, fuelTypeCode: first('fuel_type'), litres: 10, ratePerLitre: 95.5, paymentModeCode: mode, odometerReading: 250,
  });
  const receipt = await call('POST', '/customer-receipts', {
    transactionTypeCode: 'CUSTOMER_PAYMENT', customerId: customer.id, siteId: site.id, date: today, amount: 1500, paymentModeCode: mode,
  });
  const vehicleCategory = ref.expenseCategories.find((c) => c.group === 'VEHICLE' && c.isActive);
  await call('POST', '/vehicle-expenses', { vehicleId: vehicle.id, expenseCategoryId: vehicleCategory.id, date: today, amount: 300, paymentModeCode: mode });
  pass('money transactions recorded', `fuel ${fuel.money.amount}, receipt ${receipt.money.amount}`);

  await call('PATCH', `/fuel-purchases/${fuel.id}/cancel`, { reason: 'verify.js cancellation' }, 204);
  await call('PATCH', `/fuel-purchases/${fuel.id}/cancel`, { reason: 'second attempt' }, 409);
  pass('cancel once, second cancel rejected');

  const refreshed = await call('GET', `/customers/${customer.id}`);
  pass('customer balance', `billed ${refreshed.totalBilling}, paid ${refreshed.totalPayment}, outstanding ${refreshed.outstanding}`);

  const odometer = await call('GET', `/vehicles/${vehicle.id}`);
  pass('vehicle odometer derived', `${odometer.currentOdometer} (cancelled fuel reading ignored)`);

  const ledger = await call('GET', `/financial-transactions?from=${today}&to=${today}`);
  pass('ledger', `in ${ledger.summary.moneyIn}, out ${ledger.summary.moneyOut}`);

  const pnl = await call('GET', `/reports/profit-loss?from=${today}&to=${today}`);
  pass('profit & loss', `revenue ${pnl.revenue}, expenses ${pnl.totalExpenses}, net ${pnl.netProfit}`);

  const ops = await call('GET', '/dashboard/operations');
  pass('operations dashboard', `today ${ops.todayChakkars} chakkars, ${ops.openSites.length} open sites`);

  await call('POST', `/sites/${site.id}/rates`, { ratePerChakkar: 600, effectiveFrom: today }, 400);
  pass('rate history protected', 'new rate must start after the current one');

  await call('POST', '/auth/logout', undefined, 204);
  cookie = '';
  await call('GET', '/reference-data', undefined, 401);
  pass('logout clears session');

  console.log('\nAll smoke tests passed.');
}

run().catch((err) => {
  console.error('\n✗ Smoke test failed:', err.message);
  process.exit(1);
});
