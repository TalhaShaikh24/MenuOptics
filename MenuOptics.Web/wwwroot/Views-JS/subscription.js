// subscription.js — Subscription page scripts.

let currentSubscriptionData = null;

$(document).ready(function () {
    loadSubscriptionDetails();

    $('#btnRefreshSubscription').on('click', function () {
        loadSubscriptionDetails();
    });

    $('#btnCancelSubscription').on('click', function () {
        openModal('cancelSubscriptionModal');
    });

    $('#btnConfirmCancelSub').on('click', function () {
        cancelSubscription();
    });

    $('#btnRenewSubscription').on('click', function () {
        renewSubscription();
    });
});

function loadSubscriptionDetails() {
    $.ajax({
        url: '/api/SubscriptionApi/GetDetails',
        type: 'GET',
        contentType: 'application/json',
        success: function (response) {
            if (response && response.status === 200 && response.data) {
                currentSubscriptionData = response.data;
                renderSubscription(response.data);
            } else {
                showNotification(response?.responseMsg || 'Failed to load subscription details.', 'error');
            }
        },
        error: function (xhr) {
            const errorMsg = xhr.responseJSON?.responseMsg || 'Unable to load subscription details.';
            showNotification(errorMsg, 'error');
        }
    });
}

function renewSubscription() {
    const btn = $('#btnRenewSubscription');
    const endpoint = btn.data('endpoint') || '/api/SubscriptionApi/CreateCheckout';
    const originalHtml = btn.html();
    btn.prop('disabled', true).html('<i class="fas fa-spinner fa-spin"></i> Preparing Checkout...');

    $.ajax({
        url: endpoint,
        type: 'POST',
        contentType: 'application/json',
        data: JSON.stringify({ plan: 'professional' }),
        success: function (response) {
            if (response && response.status === 200 && response.data) {
                if (response.data.url) {
                    window.location.href = response.data.url;
                } else if (response.data.sessionId) {
                    window.location.href = `https://checkout.stripe.com/c/pay/${response.data.sessionId}`;
                }
            } else {
                btn.prop('disabled', false).html(originalHtml);
                showNotification(response?.responseMsg || 'Failed to initiate checkout session.', 'error');
            }
        },
        error: function (xhr) {
            btn.prop('disabled', false).html(originalHtml);
            const errorMsg = xhr.responseJSON?.responseMsg || 'Error creating checkout session.';
            showNotification(errorMsg, 'error');
        }
    });
}

function cancelSubscription() {
    const $btn = $('#btnConfirmCancelSub');
    $btn.prop('disabled', true).html('<i class="fas fa-spinner fa-spin"></i> Canceling...');

    $.ajax({
        url: '/api/SubscriptionApi/Cancel',
        type: 'POST',
        contentType: 'application/json',
        success: function (response) {
            $btn.prop('disabled', false).html('<i class="fas fa-ban"></i> Confirm Cancellation');
            closeModal('cancelSubscriptionModal');

            if (response && response.status === 200) {
                showNotification('Subscription has been canceled successfully.', 'success');
                loadSubscriptionDetails();
            } else {
                showNotification(response?.responseMsg || 'Failed to cancel subscription.', 'error');
            }
        },
        error: function (xhr) {
            $btn.prop('disabled', false).html('<i class="fas fa-ban"></i> Confirm Cancellation');
            closeModal('cancelSubscriptionModal');
            const errorMsg = xhr.responseJSON?.responseMsg || 'Error canceling subscription.';
            showNotification(errorMsg, 'error');
        }
    });
}

function renderSubscription(data) {

    const status = (data.subscriptionStatus || 'Pending').toLowerCase();

    const $statusText = $('#statStatusText');
    const $statusIcon = $('#statStatusIcon');
    $statusIcon.removeClass('active inactive expiring pending');

    const statusConfig = {
        active: {
            text: 'Active', color: '#059669', iconClass: 'active', iconHtml: '<i class="fas fa-check-circle"></i>',
            subText: 'All features unlocked', showCancel: true, actionHtml: null, endpoint: null, alert: null
        },
        trialing: {
            text: 'Trialing', color: '#059669', iconClass: 'active', iconHtml: '<i class="fas fa-check-circle"></i>',
            subText: 'All features unlocked', showCancel: true, actionHtml: null, endpoint: null, alert: null
        },
        past_due: {
            text: 'Past Due', color: '#d97706', iconClass: 'expiring', iconHtml: '<i class="fas fa-exclamation-circle"></i>',
            subText: 'Payment past due', showCancel: true,
            actionHtml: '<i class="fas fa-credit-card"></i> Pay Now / Activate',
            endpoint: '/api/SubscriptionApi/Renew',
            alert: ['Payment Past Due', 'Your recent subscription payment could not be processed. Please retry payment to avoid service interruption.']
        },
        unpaid: {
            text: 'Past Due', color: '#d97706', iconClass: 'expiring', iconHtml: '<i class="fas fa-exclamation-circle"></i>',
            subText: 'Payment past due', showCancel: true,
            actionHtml: '<i class="fas fa-credit-card"></i> Pay Now / Activate',
            endpoint: '/api/SubscriptionApi/Renew',
            alert: ['Payment Past Due', 'Your recent subscription payment could not be processed. Please retry payment to avoid service interruption.']
        },
        failed: {
            text: 'Expired', color: '#dc2626', iconClass: 'inactive', iconHtml: '<i class="fas fa-times-circle"></i>',
            subText: 'Subscription inactive', showCancel: false,
            actionHtml: '<i class="fas fa-redo"></i> Pay Now / Activate',
            endpoint: '/api/SubscriptionApi/Renew',
            alert: ['Subscription Inactive', 'Your subscription has expired or payment failed. Please reactivate now to regain access.']
        },
        expired: {
            text: 'Expired', color: '#dc2626', iconClass: 'inactive', iconHtml: '<i class="fas fa-times-circle"></i>',
            subText: 'Subscription inactive', showCancel: false,
            actionHtml: '<i class="fas fa-redo"></i> Pay Now / Reactivate',
            endpoint: '/api/SubscriptionApi/Renew',
            alert: ['Subscription Inactive', 'Your subscription has expired or payment failed. Please reactivate now to regain access.']
        },
        incomplete_expired: {
            text: 'Expired', color: '#dc2626', iconClass: 'inactive', iconHtml: '<i class="fas fa-times-circle"></i>',
            subText: 'Subscription inactive', showCancel: false,
            actionHtml: '<i class="fas fa-redo"></i> Pay Now / Activate',
            endpoint: '/api/SubscriptionApi/Renew',
            alert: ['Subscription Inactive', 'Your subscription has expired or payment failed. Please reactivate now to regain access.']
        },
        canceled: {
            text: 'Canceled', color: '#6b7280', iconClass: 'inactive', iconHtml: '<i class="fas fa-ban"></i>',
            subText: 'Subscription canceled', showCancel: false,
            actionHtml: '<i class="fas fa-redo"></i> Pay Now / Activate',
            endpoint: '/api/SubscriptionApi/Renew',
            alert: ['Subscription Canceled', 'Your subscription is currently canceled. Click reactivate to restore full access.']
        }
    };

    const cfg = statusConfig[status] || {
        text: 'Pending', color: '#d97706', iconClass: 'pending', iconHtml: '<i class="fas fa-clock"></i>',
        subText: 'Pending payment', showCancel: false,
        actionHtml: '<i class="fas fa-credit-card"></i> Pay / Activate',
        endpoint: '/api/SubscriptionApi/CreateCheckout',
        alert: ['Pending Activation', 'Please complete payment to activate your restaurant subscription.']
    };

    $statusText.text(cfg.text).css('color', cfg.color);
    $statusIcon.addClass(cfg.iconClass).html(cfg.iconHtml);
    $('#statStatusSub').text(cfg.subText);

    if (cfg.alert) {
        showAlertBanner(cfg.alert[0], cfg.alert[1]);
    } else {
        $('#paymentAlertCard').hide();
    }

    const hasStripeIds = Boolean(data.stripeCustomerId || data.stripeSubscriptionId);
    const checkoutEndpoint = hasStripeIds
        ? '/api/SubscriptionApi/Renew'
        : '/api/SubscriptionApi/CreateCheckout';

    $('#btnCancelSubscription').toggle(cfg.showCancel);
    if (cfg.actionHtml) {
        $('#btnRenewSubscription').data('endpoint', checkoutEndpoint).show().html(cfg.actionHtml);
    } else {
        $('#btnRenewSubscription').removeData('endpoint').hide();
    }

    $('#statPlanText').text('Yearly Plan');

    if (data.currentPeriodEnd) {
        const endDt = new Date(data.currentPeriodEnd);
        $('#statRenewalText').text(endDt.toLocaleDateString('en-US', { year: 'numeric', month: 'short', day: 'numeric' }));
    } else {
        $('#statRenewalText').text('N/A');
    }

    if (data.amount != null) {
        const currency = data.currency || 'CAD';
        $('#statAmountText').text(`$${parseFloat(data.amount).toFixed(2)} ${currency}`);
        $('#pkgPriceDisplay').html(`$${parseFloat(data.amount).toFixed(2)} <span>/${(data.interval || 'year')}</span>`);
    } else {
        $('#statAmountText').text('$75 / mo');
        $('#pkgPriceDisplay').html('$75 <span>/month</span>');
    }

    $('#infoRestaurantName').text(data.restaurantName || '--');
    $('#infoEmail').text(data.email || '--');
    const interval = data.interval ? (data.interval.charAt(0).toUpperCase() + data.interval.slice(1)) : 'Annual (Yearly)';
    $('#infoBillingCycle').text(interval);

    if (data.paymentMethodBrand && data.paymentMethodLast4) {
        $('#infoPaymentMethod').text(`${data.paymentMethodBrand.toUpperCase()} •••• ${data.paymentMethodLast4}`);
    } else {
        $('#infoPaymentMethod').text('Card on file');
    }

    $('#infoSubId').text(data.stripeSubscriptionId || 'N/A');
}

function showAlertBanner(title, message) {
    const $card = $('#paymentAlertCard');
    $('#alertTitle').html(`<i class="fas fa-exclamation-triangle"></i> ${title}`);
    $('#alertMessage').text(message);
    $card.show();
}
