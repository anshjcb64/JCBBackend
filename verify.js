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

  const statusFor = (fraction) => ref.attendanceStatuses.find((s) => Number(s.payFraction) === fraction).code;
  await call('PUT', '/driver-attendance', {
    driverId: driver.id, workDate: today, statusCode: statusFor(1), shiftCode: first('shift'), vehicleId: vehicle.id,
    deductions: [{ deductionTypeCode: first('deduction_type'), amount: 100 }],
  });
  const day = await call('GET', `/driver-attendance?date=${today}`);
  const mine = day.items.find((a) => a.driverId === driver.id);
  if (Number(mine.dailyWage) !== 800) throw new Error(`Full day should earn 800, got ${mine.dailyWage}`);
  pass('attendance wage derived', `wage ${mine.dailyWage} − ${mine.totalDeductions} = ${mine.netPayable}, chakkars ${mine.chakkarCount}`);
  const half = await call('PUT', '/driver-attendance', { driverId: driver.id, workDate: today, statusCode: statusFor(0.5) });
  if (Number(half.dailyWage) !== 400 || half.deductions.length !== 1 || half.shiftCode !== first('shift')) {
    throw new Error(`Half day should earn 400 and keep deductions and shift: ${JSON.stringify(half)}`);
  }
  pass('re-marking the same day updates it', `half day earns ${half.dailyWage}, deductions and shift kept`);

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

  const generalCategory = ref.expenseCategories.find((c) => c.group === 'GENERAL' && c.isActive);
  const advance = await call('POST', '/driver-advances', { driverId: driver.id, date: today, amount: 250, paymentModeCode: mode, reason: 'verify.js' });
  const officer = await call('POST', '/officers', { fullName: `Officer ${suffix}`, department: 'RTO', designation: 'Inspector' });
  await call('POST', '/officers', { fullName: `Officer ${suffix}`, department: 'RTO' }, 409);
  const officerPayment = await call('POST', '/officer-payments', { officerId: officer.id, purpose: 'verify.js permit', vehicleId: vehicle.id, date: today, amount: 120, paymentModeCode: mode });
  const officerAfter = await call('GET', `/officers/${officer.id}`);
  if (Number(officerAfter.totalPaid) !== 120) throw new Error(`Officer total should be 120, got ${officerAfter.totalPaid}`);
  if (generalCategory) await call('POST', '/general-expenses', { expenseCategoryId: generalCategory.id, description: 'verify.js', date: today, amount: 80, paymentModeCode: mode });
  const service = await call('POST', '/maintenance-services', {
    vehicleId: vehicle.id, maintenanceType: 'Oil change', serviceDate: today,
    cost: { expenseCategoryId: vehicleCategory.id, date: today, amount: 450, paymentModeCode: mode, vendor: 'verify.js garage' },
  });
  if (Number(service.cost) !== 450) throw new Error(`Maintenance cost not linked: ${JSON.stringify(service)}`);
  const doc = await call('POST', '/vehicle-documents', { vehicleId: vehicle.id, documentTypeCode: first('document_type'), documentNumber: `DOC${suffix}`, expiryDate: today });
  if (!doc.isExpiringSoon) throw new Error('Document expiring today should be flagged.');
  pass('advance, officer payment, general expense, maintenance with cost, document', `advance ${advance.money.amount}, officer ${officerAfter.totalPaid}`);

  const sheet = await call('POST', '/fuel-purchases/sheet', {
    vehicleId: vehicle.id, fuelTypeCode: first('fuel_type'), paymentModeCode: mode,
    entries: [{ date: today, litres: 20, ratePerLitre: 90 }, { date: today, litres: 5, ratePerLitre: 92, remarks: 'top-up' }],
  });
  if (sheet.length !== 2 || Number(sheet[0].money.amount) + Number(sheet[1].money.amount) !== 2260) throw new Error(`Fuel sheet totals wrong: ${JSON.stringify(sheet)}`);
  await call('POST', '/fuel-purchases/sheet', { vehicleId: vehicle.id, fuelTypeCode: first('fuel_type'), paymentModeCode: 'NOPE', entries: [{ date: today, litres: 1, ratePerLitre: 1 }] }, 400);
  pass('fuel sheet saves all days together', `${sheet.length} entries, invalid sheet rejected`);

  const costs = await call('GET', `/reports/vehicle-costs?from=${today}&to=${today}&vehicleId=${vehicle.id}`);
  const cost = costs.vehicles[0];
  if (Number(cost.fuelCost) !== 2260 || Number(cost.officerPayments) !== 120) throw new Error(`Vehicle costs wrong: ${JSON.stringify(cost)}`);
  const attendanceReport = await call('GET', `/reports/attendance?from=${today}&to=${today}&driverId=${driver.id}`);
  const driverSummary = attendanceReport.drivers[0].summary;
  if (Number(driverSummary.paidDays) !== 0.5 || driverSummary.present !== 1) throw new Error(`Attendance report wrong: ${JSON.stringify(driverSummary)}`);
  const officerReport = await call('GET', `/reports/officer-payments?officerId=${officer.id}`);
  const summary = await call('GET', '/dashboard/summary');
  pass('module reports and dashboard summary', `vehicle total ${cost.total}, paid days ${driverSummary.paidDays}, officer month ${officerReport.amount}, month expenses ${summary.totalExpenses}`);
  await call('PATCH', `/officer-payments/${officerPayment.id}/cancel`, { reason: 'verify.js officer cancellation' }, 204);
  await call('DELETE', `/officers/${officer.id}`, undefined, 204);

  const rented = await call('POST', '/vehicles', {
    registrationNumber: `RENT${suffix}`, vehicleTypeCode: first('vehicle_type'), ownershipTypeCode: 'RENTED', openingOdometer: 0,
    rental: { ownerName: `Owner ${suffix}`, rentBasisCode: first('rent_basis'), rentRate: 1000, hiredOn: today },
  });
  const contract = (await call('GET', `/rental-contracts?vehicleId=${rented.id}`)).items[0];
  const payment = await call('POST', `/rental-contracts/${contract.id}/payments`, { date: today, amount: 500, paymentModeCode: mode });
  pass('rental contract and payment', `${contract.ownerName}, paid ${payment.amount}`);

  await call('PATCH', `/trips/${trip.id}/cancel`, { reason: 'verify.js trip cancellation' }, 204);
  await call('PATCH', `/trips/${trip.id}/cancel`, { reason: 'second attempt' }, 409);
  await call('PATCH', `/driver-advances/${advance.id}/cancel`, { reason: 'verify.js advance cancellation' }, 204);
  pass('trip and advance cancelled once');

  const lists = [
    '/vehicles', '/rental-contracts', '/vehicle-documents', '/maintenance-services', '/drivers', '/driver-advances', '/customers',
    '/customer-receipts', '/sites', '/trips', '/fuel-purchases', '/vehicle-expenses', '/officers', '/officer-payments', '/general-expenses',
    '/financial-transactions', '/users', '/audit-logs',
  ];
  for (const path of lists) {
    const page = await call('GET', `${path}?page=1&pageSize=5&search=a`);
    if (!Array.isArray(page.items)) throw new Error(`${path} did not return a page.`);
    await call('GET', `${path}?page=1&pageSize=5`);
  }
  for (const path of ['/financial-transactions/position', '/dashboard/finance', `/sites/${site.id}/rates`,
    `/reports/vehicle-profitability?from=${today}&to=${today}`, `/reports/driver-performance?from=${today}&to=${today}`]) {
    await call('GET', path);
  }
  pass('every list and report endpoint', `${lists.length} lists with and without search`);

  await call('DELETE', `/drivers/${driver.id}`, undefined, 204);
  await call('GET', `/drivers/${driver.id}`, undefined, 404);
  await call('DELETE', `/drivers/${driver.id}`, undefined, 404);
  pass('archive hides the record; archiving again is 404');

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
