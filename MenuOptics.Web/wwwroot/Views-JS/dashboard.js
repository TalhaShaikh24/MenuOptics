let trendChartInstance = null;
let categoryChartInstance = null;


$(document).ready(function () {
    initDashboardCharts();

    $('#dateRange').customRangeFilter({
        initialFilter: 'Last 30 Days',
        onApplyFilter: function (filterType, selectedDates) {
            const startDate = DateFormatter.formatDashUS(selectedDates.startDate);
            const endDate = DateFormatter.formatDashUS(selectedDates.endDate);
            loadDashboardData(startDate, endDate);
        }
    });

    loadDashboardData();
});


function escapeHtml(text) {
    return String(text || '')
        .replace(/&/g, '&amp;')
        .replace(/</g, '&lt;')
        .replace(/>/g, '&gt;')
        .replace(/"/g, '&quot;');
}

function initDashboardCharts() {
    const trendCtx = document.getElementById('dashboardTrendChart');
    if (trendCtx && typeof Chart !== 'undefined') {
        trendChartInstance = new Chart(trendCtx, {
            type: 'line',
            data: {
                labels: [],
                datasets: [
                    {
                        label: 'Revenue ($)',
                        data: [],
                        borderColor: '#f08d11',
                        backgroundColor: 'rgba(240, 141, 17, 0.14)',
                        borderWidth: 2.5,
                        tension: 0.35,
                        fill: true,
                        pointRadius: 2,
                        pointHoverRadius: 5
                    },
                    {
                        label: 'Food Cost ($)',
                        data: [],
                        borderColor: '#2563eb',
                        backgroundColor: 'rgba(37, 99, 235, 0.08)',
                        borderWidth: 2,
                        tension: 0.35,
                        fill: true,
                        pointRadius: 2,
                        pointHoverRadius: 5
                    }
                ]
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                interaction: { mode: 'index', intersect: false },
                plugins: {
                    legend: { position: 'top' }
                },
                scales: {
                    y: {
                        beginAtZero: true,
                        ticks: {
                            callback: value => '$' + value.toLocaleString()
                        }
                    }
                }
            }
        });
    }

    const catCtx = document.getElementById('dashboardCategoryChart');
    if (catCtx && typeof Chart !== 'undefined') {
        categoryChartInstance = new Chart(catCtx, {
            type: 'doughnut',
            data: {
                labels: [],
                datasets: [{
                    data: [],
                    backgroundColor: [
                        '#f08d11',
                        '#2563eb',
                        '#059669',
                        '#7c3aed',
                        '#ec4899',
                        '#6b7280'
                    ],
                    borderWidth: 2,
                    borderColor: '#ffffff'
                }]
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                cutout: '62%',
                plugins: {
                    legend: {
                        position: 'bottom',
                        labels: { boxWidth: 12, padding: 12 }
                    },
                    tooltip: {
                        callbacks: {
                            label: ctx => `${ctx.label}: $${Number(ctx.raw).toLocaleString()}`
                        }
                    }
                }
            }
        });
    }
}

function renderTopPerformers(items) {
    const $box = $('#topPerformersContainer');
    if (!$box.length) return;

    if (!items || !items.length) {
        $box.html('<p style="color: #6b7280; font-size: 13.5px; margin: 0;">No menu sales found for the selected date range.</p>');
        return;
    }

    const html = items.map((item, idx) => {
        const name = escapeHtml(item.menuItemName);
        const cat = escapeHtml(item.categoryName);
        const sold = Number(item.sold || 0);
        const rev = Number(item.revenue || 0);
        const foodCostPct = Number(item.foodCostPercentage || 0);
        const badgeClass = foodCostPct <= 30 ? 'good' : (foodCostPct <= 35 ? 'preparing' : 'low');

        return `
            <div class="top-performer-item">
                <div style="display: flex; align-items: center; gap: 12px; min-width: 0;">
                    <span class="top-performer-rank">${idx + 1}</span>
                    <div style="min-width: 0;">
                        <div style="font-weight: 600; color: #111827; font-size: 14px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis;">
                            ${name}
                        </div>
                        <div class="top-performer-meta">
                            ${cat} &bull; ${sold.toLocaleString()} sold
                            <span class="status-badge ${badgeClass}" style="margin-left: 6px; font-size: 11px; padding: 2px 7px;">${foodCostPct.toFixed(1)}% food cost</span>
                        </div>
                    </div>
                </div>
                <div class="top-performer-right">
                    <div class="top-performer-revenue">$${rev.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}</div>
                </div>
            </div>`;
    }).join('');

    $box.html(html);
}

function loadDashboardData(startDate = null, endDate = null) {
    let url = '/api/DashboardApi/GetDashboardSummary?';
    if (startDate) url += `startDate=${encodeURIComponent(startDate)}&`;
    if (endDate) url += `endDate=${encodeURIComponent(endDate)}`;

    LoadingComponent.show('#dashboardContent', 'Loading dashboard...');

    ajaxRequest({
        url: url,
        method: 'GET',
        showMessage: false,
        onSuccess: function (response) {
            const data = response?.data;
            if (!data) return;

            const kpis = data.kpis;
            if (kpis) {
                const rev = Number(kpis.revenue || 0);
                const sold = Number(kpis.menuSold || 0);
                const avgCost = Number(kpis.avgFoodCost || 0);
                const activeItems = Number(kpis.activeMenuItems || 0);
                const activeIngs = Number(kpis.activeIngredients || 0);

                $('#kpiRevenue').text('$' + rev.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 }));
                $('#kpiMenuSold').text(sold.toLocaleString());
                $('#kpiAvgFoodCost').text('$' + avgCost.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 }));
                $('#kpiActiveMenuItems').text(activeItems.toLocaleString());
                $('#kpiActiveIngredients').text(activeIngs.toLocaleString());
            }

            if (trendChartInstance && Array.isArray(data.trend)) {
                trendChartInstance.data.labels = data.trend.map(t => t.label);
                trendChartInstance.data.datasets[0].data = data.trend.map(t => Number(t.revenue || 0));
                trendChartInstance.data.datasets[1].data = data.trend.map(t => Number(t.foodCost || 0));
                trendChartInstance.update();
            }

            if (categoryChartInstance && Array.isArray(data.categoryBreakdown)) {
                categoryChartInstance.data.labels = data.categoryBreakdown.map(c => c.categoryName);
                categoryChartInstance.data.datasets[0].data = data.categoryBreakdown.map(c => Number(c.revenue || 0));
                categoryChartInstance.update();
            }

            renderTopPerformers(data.topPerformers || []);
        },
        onError: function () {
            renderTopPerformers([]);
        },
        onComplete: function () {
            LoadingComponent.hide('#dashboardContent');
        }
    });
}

