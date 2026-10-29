#pragma once
#include "common.h"
#include <unordered_set>

inline bool validate_tray_menu(const wb_tray_menu_item* items, int count) {
    if (count < 0 || count > 1024 || (count > 0 && !items)) {
        fail("Invalid tray menu array.");
        return false;
    }
    std::unordered_set<int> ids{0};
    for (int i = 0; i < count; ++i) {
        const auto& item = items[i];
        if (item.id <= 0 || !item.text || ids.count(item.id) || !ids.count(item.parent_id)) {
            fail("Invalid tray menu ID, parent or text.");
            return false;
        }
        ids.insert(item.id);
    }
    return true;
}
