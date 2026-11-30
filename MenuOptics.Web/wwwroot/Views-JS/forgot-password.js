// forgot-password.js — Forgot & Reset Password flow

$(document).ready(function () {
    const prefilledEmail = getQueryParam('email');
    if (prefilledEmail) {
        $('#forgotIdentifier').val(decodeURIComponent(prefilledEmail));
    }
    $('#forgotIdentifier').focus();
    function showForgotStep(stepId) {
        $('#step-forgot-email, #step-reset-password, #step-reset-success').hide();
        $('#' + stepId).show();
    }
    function requestResetOtp($btn) {
        var email = $.trim($('#forgotIdentifier').val());
        if (!email) {
            showNotification('Please enter your email address or username.', 'error');
            return;
        }

        if ($btn) setBtnLoading($btn, true);

        ajaxRequest({
            url: '/api/UserApi/ForgotPassword',
            method: 'POST',
            data: email,
            showMessage: false,
            onSuccess: function (response) {
                if (response.data && response.data.userId) {
                    $('#resetUserId').val(response.data.userId);
                }
                showNotification(response.responseMsg || 'Verification code sent to your email.', 'success');
                showForgotStep('step-reset-password');
                $('#resetOtpCode').focus();
            },
            onError: function (xhr) {
                var msg = (xhr.responseJSON && xhr.responseJSON.responseMsg)
                    ? xhr.responseJSON.responseMsg
                    : 'Could not send verification code. Please check your email/username.';
                showNotification(msg, 'error');
            },
            onComplete: function () {
                if ($btn) setBtnLoading($btn, false);
            }
        });
    }

    $('#sendResetCodeBtn').on('click', function () {
        requestResetOtp($(this));
    });

    $('#forgotIdentifier').on('keydown', function (e) {
        if (e.key === 'Enter') $('#sendResetCodeBtn').trigger('click');
    });

    $('#resendResetOtpLink').on('click', function (e) {
        e.preventDefault();
        $('#resetOtpCode').val('');
        requestResetOtp(null);
    });

    $('#resetPasswordBtn').on('click', function () {
        var userId = parseInt($('#resetUserId').val(), 10);
        var otp = $.trim($('#resetOtpCode').val());
        var newPassword = $('#newPassword').val();
        var confirmPassword = $('#confirmNewPassword').val();

        if (!otp || otp.length !== 6) {
            showNotification('Please enter the 6-digit verification code.', 'error');
            return;
        }
        if (!newPassword || newPassword.length < 6) {
            showNotification('Password must be at least 6 characters long.', 'error');
            return;
        }
        if (newPassword !== confirmPassword) {
            showNotification('Passwords do not match.', 'error');
            return;
        }

        var $btn = $(this);
        setBtnLoading($btn, true);

        ajaxRequest({
            url: '/api/UserApi/ResetPassword',
            method: 'POST',
            data: {
                UserId: userId,
                Otp: otp,
                NewPassword: newPassword
            },
            showMessage: false,
            onSuccess: function (response) {
                showNotification(response.responseMsg || 'Password reset successfully.', 'success');
                showForgotStep('step-reset-success');
            },
            onError: function (xhr) {
                var msg = (xhr.responseJSON && xhr.responseJSON.responseMsg)
                    ? xhr.responseJSON.responseMsg
                    : 'Failed to reset password. Please check your verification code.';
                showNotification(msg, 'error');
            },
            onComplete: function () {
                setBtnLoading($btn, false);
            }
        });
    });

    $('#confirmNewPassword').on('keydown', function (e) {
        if (e.key === 'Enter') $('#resetPasswordBtn').trigger('click');
    });
});
