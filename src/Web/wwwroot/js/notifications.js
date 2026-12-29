(function ($) {
    'use strict';

    var pollTimer = null;

    function escapeHtml(value) {
        return String(value || '')
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;');
    }

    function formatWhen(value) {
        var date = new Date(value);
        if (isNaN(date.getTime())) {
            return '';
        }
        return date.toLocaleString();
    }

    function render(data) {
        var unread = data.unreadCount || data.UnreadCount || 0;
        var items = data.items || data.Items || [];
        var $badge = $('#notification-badge');
        if (unread > 0) {
            $badge.text(unread > 99 ? '99+' : String(unread)).removeClass('d-none');
        } else {
            $badge.addClass('d-none');
        }

        var $list = $('#notification-list');
        $list.empty();
        if (!items.length) {
            $list.append('<div class="px-3 py-3 text-muted small">No notifications.</div>');
            return;
        }

        items.forEach(function (item) {
            var unreadClass = item.isRead || item.IsRead ? '' : ' notification-unread';
            var id = item.id || item.Id;
            var link = id ? ('/Notifications/Open/' + id) : (item.linkUrl || item.LinkUrl || '#');
            var $row = $('<a class="dropdown-item notification-item' + unreadClass + '" href="' + escapeHtml(link) + '"></a>');
            $row.attr('data-id', id);
            $row.append($('<div class="fw-semibold small"></div>').text(item.title || item.Title || 'Notification'));
            $row.append($('<div class="small"></div>').text(item.message || item.Message || ''));
            $row.append($('<div class="text-muted small"></div>').text(formatWhen(item.createdAt || item.CreatedAt)));
            $list.append($row);
        });
    }

    function loadNotifications() {
        return $.getJSON('/api/notifications').done(render);
    }

    $(function () {
        if (!$('#notification-bell').length) {
            return;
        }

        window.refreshErpNotifications = loadNotifications;
        loadNotifications();
        pollTimer = window.setInterval(loadNotifications, 20000);

        $('#notification-bell').on('show.bs.dropdown', function () {
            loadNotifications();
        });

        $('#notification-list').on('click', '.notification-item', function () {
            var id = $(this).data('id');
            if (!id) {
                return;
            }
            $.ajax({
                url: '/api/notifications/' + id + '/read',
                method: 'POST'
            });
        });

        $('#btn-notifications-read-all').on('click', function (e) {
            e.preventDefault();
            e.stopPropagation();
            $.ajax({
                url: '/api/notifications/read-all',
                method: 'POST'
            }).done(loadNotifications);
        });
    });
})(jQuery);
