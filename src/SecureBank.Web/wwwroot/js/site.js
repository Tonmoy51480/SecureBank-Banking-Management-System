document.addEventListener('DOMContentLoaded', () => {
    // Highlight active navigation link based on current path
    const currentPath = window.location.pathname.toLowerCase();
    document.querySelectorAll('.sb-navbar .nav-link').forEach(link => {
        const href = link.getAttribute('href');
        if (!href) return;
        const normalized = href.toLowerCase();
        if (normalized === currentPath || (currentPath === '/' && normalized === '/')) {
            link.classList.add('active');
            link.setAttribute('aria-current', 'page');
        }
    });

    // Interactive EMI quick-calculator on Services / Homepage if present
    const emiForm = document.getElementById('sbQuickEmiForm');
    if (emiForm) {
        emiForm.addEventListener('submit', async (e) => {
            e.preventDefault();
            const principal = document.getElementById('emiPrincipal')?.value;
            const rate = document.getElementById('emiRate')?.value;
            const term = document.getElementById('emiTerm')?.value;
            const output = document.getElementById('sbQuickEmiResult');
            if (!output) return;

            try {
                const resp = await fetch(`/Loan/CalculateEMI?principal=${encodeURIComponent(principal)}&annualRate=${encodeURIComponent(rate)}&termMonths=${encodeURIComponent(term)}`);
                if (!resp.ok) {
                    const err = await resp.json();
                    output.innerHTML = `<div class="alert alert-danger py-2 small mb-0">${err.error || 'Invalid input values.'}</div>`;
                    return;
                }
                const data = await resp.json();
                output.innerHTML = `
                    <div class="p-3 rounded-3 bg-sb-light border">
                        <div class="row g-2 text-center">
                            <div class="col-4">
                                <div class="small text-muted">Monthly EMI</div>
                                <div class="fw-bold text-sb-red">BDT ${Number(data.monthlyEmi).toLocaleString()}</div>
                            </div>
                            <div class="col-4">
                                <div class="small text-muted">Total Interest</div>
                                <div class="fw-bold text-sb-navy">BDT ${Number(data.totalInterest).toLocaleString()}</div>
                            </div>
                            <div class="col-4">
                                <div class="small text-muted">Total Payable</div>
                                <div class="fw-bold text-sb-navy">BDT ${Number(data.totalPayable).toLocaleString()}</div>
                            </div>
                        </div>
                    </div>`;
            } catch {
                output.innerHTML = '<div class="alert alert-warning py-2 small mb-0">Unable to calculate EMI right now.</div>';
            }
        });
    }

    // Prevent accidental double-submission on state-changing POST forms
    document.querySelectorAll('form[method="post"]').forEach(form => {
        form.addEventListener('submit', (e) => {
            if (form.dataset.submitted === 'true') {
                e.preventDefault();
                return;
            }
            if (typeof form.checkValidity === 'function' && !form.checkValidity()) {
                return;
            }
            form.dataset.submitted = 'true';
            const btn = form.querySelector('button[type="submit"]');
            if (btn) {
                btn.disabled = true;
                btn.setAttribute('aria-busy', 'true');
            }
        });
    });
});
