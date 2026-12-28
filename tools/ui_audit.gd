extends SceneTree
# Run via tools/ui_audit.ps1 with disposable settings, checkpoints and column preferences.

var failures := 0
var checks := 0

func _initialize():
	run.call_deferred()

func wait_frames(n):
	for i in n:
		await process_frame

func inspect_panel(column, page):
	await wait_frames(6)
	var panel = column.get_parent()
	var screen = root.get_visible_rect().size
	var title = column.get_child(0).get_child(0).text
	var issues = []
	var bounds = panel.get_global_rect()
	if bounds.position.x < -1 or bounds.position.y < -1 or bounds.end.x > screen.x + 1 or bounds.end.y > screen.y - 67:
		issues.append(["bounds", bounds])
	for sc in panel.find_children("*", "ScrollContainer", true, false):
		if sc.is_visible_in_tree() and sc.get_child_count() and (sc.get_h_scroll_bar().visible or sc.get_child(0).size.x > sc.size.x + 1):
			issues.append(["scroll", sc.get_child(0).get_class(), sc.size.x, sc.get_h_scroll_bar().max_value])
			for child in sc.find_children("*", "Control", true, false):
				if child.is_visible_in_tree() and child.get_combined_minimum_size().x > sc.size.x:
					print("Overflow ", child.get_path(), " ", child.get_combined_minimum_size().x)
	for tree in panel.find_children("*", "Tree", true, false):
		if not tree.is_visible_in_tree(): continue
		var width = 0
		for c in tree.columns: width += tree.get_column_width(c)
		var bar = tree.get_children(true).filter(func(x): return x is HScrollBar and x.visible)
		if width > tree.size.x or bar.size():
			issues.append(["table", tree.get_column_title(0), tree.size.x, width])
	checks += 1
	if issues.size():
		failures += 1
		print("AUDIT ", title, " ", page, " ", issues)

func inspect_narrow(column, page):
	if root.content_scale_factor != 1.0 or root.content_scale_size.x != 1600: return
	for split in column.find_children("*", "HSplitContainer", true, false):
		if not split.is_visible_in_tree() or not split.get_child(0).visible or not split.get_child(1).visible: continue
		var before = split.split_offsets
		var details = split.get_child(1)
		var width = details.size.x
		split.split_offsets = PackedInt32Array([-1 if details is ScrollContainer else int(split.size.x)])
		await inspect_panel(column, "narrow " + page)
		verify(details.size.x <= width + 1 and details.size.x >= details.custom_minimum_size.x, "narrow divider " + page)
		split.split_offsets = before
		await wait_frames(4)

func check_edges():
	var screen = root.get_visible_rect()
	for item in root.find_children("*", "Control", true, false):
		if not item.is_visible_in_tree() or not (item is Button or item is Label or item is LineEdit): continue
		var parent = item.get_parent()
		var clipped = false
		while parent is Control:
			if parent is ScrollContainer:
				clipped = true
				break
			parent = parent.get_parent()
		if not clipped and not screen.grow(2).encloses(item.get_global_rect()):
			failures += 1
			print("AUDIT edge ", item.text.left(65), " ", item.get_global_rect())

func verify(ok, label):
	checks += 1
	if not ok:
		failures += 1
		print("AUDIT failed ", label)

func key(code, ctrl := false, shift := false):
	for down in [true, false]:
		var event := InputEventKey.new()
		event.keycode = code
		event.physical_keycode = code
		event.pressed = down
		event.ctrl_pressed = ctrl
		event.shift_pressed = shift
		root.push_input(event, true)
	await wait_frames(5)

func click_arrow(box, up, shift):
	var at = box.get_global_transform_with_canvas() * Vector2(box.size.x - 8, box.size.y * (0.25 if up else 0.75))
	var motion = InputEventMouseMotion.new()
	motion.position = at
	root.push_input(motion, true)
	for pressed in [true, false]:
		var event = InputEventMouseButton.new()
		event.position = at
		event.button_index = MOUSE_BUTTON_LEFT
		event.pressed = pressed
		event.shift_pressed = shift
		root.push_input(event, true)
	await wait_frames(4)

func visible_button(caption):
	for b in root.find_children("*", "Button", true, false):
		if b.is_visible_in_tree() and b.text == caption:
			return b
	return null

func review_auction_group(prefix):
	return await choose_menu("Review picks ▾", prefix)

func choose_menu(caption, prefix):
	var review = visible_button(caption)
	if not review: return false
	review.pressed.emit()
	await wait_frames(4)
	for menu in root.find_children("*", "PopupMenu", true, false):
		if not menu.visible: continue
		for i in menu.item_count:
			if menu.get_item_text(i).begins_with(prefix):
				menu.id_pressed.emit(menu.get_item_id(i))
				await wait_frames(4)
				return true
		menu.hide()
	return false

func panel_named(title):
	for grip in root.find_children("ResizeGrip", "Control", true, false):
		var column = grip.get_parent()
		if column.get_child(0).get_child(0).text == title:
			return column
	return null

func drag_divider(panel, caption):
	var split = panel.find_children("*", "HSplitContainer", true, false)[0]
	var left = split.get_child(0)
	var right = split.get_child(1)
	var original = left.size.x
	var goal = minf(45, right.size.x - right.get_combined_minimum_size().x)
	verify(goal > 5, caption + " has room to grow the table")
	if goal <= 5: return
	for delta in [goal, -goal]:
		var grip = split.get_drag_area_controls()[0]
		var start = grip.get_global_transform_with_canvas() * (grip.size / 2)
		var move = InputEventMouseMotion.new()
		move.position = start
		root.push_input(move, true)
		var click = InputEventMouseButton.new()
		click.button_index = MOUSE_BUTTON_LEFT
		click.position = start
		click.pressed = true
		root.push_input(click, true)
		move = InputEventMouseMotion.new()
		move.button_mask = MOUSE_BUTTON_MASK_LEFT
		move.relative = Vector2(delta, 0)
		move.position = start + move.relative
		root.push_input(move, true)
		click = InputEventMouseButton.new()
		click.button_index = MOUSE_BUTTON_LEFT
		click.position = move.position
		root.push_input(click, true)
		await inspect_panel(panel, caption + " drag " + str(delta))
		verify(absf(left.size.x - original - maxf(delta, 0)) <= 2, caption + " mouse drag " + str(delta))

func table_click(tree, local, ctrl := false, shift := false, button := MOUSE_BUTTON_LEFT, drag := 0, drag_y := 0):
	var pos = tree.get_global_transform_with_canvas() * local
	var motion = InputEventMouseMotion.new()
	motion.position = pos
	root.push_input(motion, true)
	for pressed in [true, false]:
		var click = InputEventMouseButton.new()
		click.position = pos
		click.button_index = button
		click.pressed = pressed
		click.ctrl_pressed = ctrl
		click.shift_pressed = shift
		root.push_input(click, true)
		if pressed and (drag != 0 or drag_y != 0):
			motion = InputEventMouseMotion.new()
			motion.button_mask = MOUSE_BUTTON_MASK_LEFT
			motion.relative = Vector2(drag, drag_y)
			pos += motion.relative
			motion.position = pos
			root.push_input(motion, true)
	await wait_frames(4)

func picked_ids(tree):
	return tree.get_root().get_children().filter(func(row): return is_equal_approx(row.get_custom_bg_color(0).a, 0.22)).map(func(row): return row.get_metadata(0))

func staff_table_input(tree, employees_tab, candidates_tab):
	var rows = tree.get_root().get_children()
	verify(rows.size() >= 3, "staff selection fixture")
	if rows.size() < 3: return
	var first = tree.get_item_area_rect(rows[0], 0).get_center()
	var third = tree.get_item_area_rect(rows[2], 0).get_center()
	await table_click(tree, first)
	await table_click(tree, third, true)
	verify(picked_ids(tree) == [rows[0].get_metadata(0), rows[2].get_metadata(0)], "Ctrl-click adds a nonadjacent applicant")
	await table_click(tree, third, true)
	verify(picked_ids(tree) == [rows[0].get_metadata(0)], "Ctrl-click removes an applicant")
	await table_click(tree, first, false, true)
	var selection = picked_ids(tree)
	verify(selection.size() == 3, "Shift-click selects a range")
	var wages = 0
	for i in 3: wages += int(rows[i].get_text(3).replace("$", "").replace(",", ""))
	var summary = panel_named("Staff").find_children("*", "Label", true, false).filter(func(l): return l.text.contains("total if hired"))
	verify(summary.size() == 1 and summary[0].text.replace(",", "").contains("3 selected · $" + str(wages) + " extra"), "selected applicant wages")
	var original = rows.map(func(row): return row.get_metadata(0))
	var x = tree.get_theme_stylebox("panel").get_margin(SIDE_LEFT)
	for i in 3: x += tree.get_column_width(i)
	var header = Vector2(x + 20, tree.get_item_area_rect(rows[0], 0).position.y / 2)
	for direction in [1, -1, 0]:
		await table_click(tree, header)
		var sorted_rows = tree.get_root().get_children()
		var pay = sorted_rows.map(func(row): return int(row.get_text(3).replace("$", "").replace(",", "")))
		var expected = pay.duplicate()
		expected.sort()
		if direction < 0: expected.reverse()
		if direction == 0:
			verify(sorted_rows.map(func(row): return row.get_metadata(0)) == original, "restore unsorted staff order")
		else:
			verify(pay == expected and pay.min() != pay.max(), "sort pay numerically " + str(direction))
		verify(picked_ids(tree).size() == selection.size() and selection.all(func(id): return id in picked_ids(tree)), "sorting keeps staff picks")
	var width = tree.get_column_width(2)
	await table_click(tree, Vector2(x - 1, header.y), false, false, MOUSE_BUTTON_LEFT, -12)
	verify(tree.get_column_width(2) == width - 12 and tree.get_column_title(2) == "Skill", "resize skill without sorting")
	await table_click(tree, header, false, false, MOUSE_BUTTON_RIGHT)
	var menus = root.find_children("*", "PopupMenu", true, false).filter(func(m): return m.visible)
	verify(menus.size() == 1, "right click staff header opens columns")
	if menus.size() == 1:
		var menu = menus[0]
		for i in menu.item_count:
			if menu.get_item_text(i).ends_with("Daily pay"):
				menu.id_pressed.emit(menu.get_item_id(i))
				await wait_frames(5)
				break
		verify(tree.columns == 4 and picked_ids(tree) == selection, "hide pay column and preserve selection")
		menu.id_pressed.emit(menu.get_item_id(menu.item_count - 1))
		await wait_frames(5)
		verify(tree.columns == 5 and tree.get_column_width(2) == width, "reset staff columns")
	employees_tab.pressed.emit()
	await wait_frames(4)
	verify(picked_ids(tree).is_empty(), "employees do not inherit candidate picks")
	await table_click(tree, tree.get_item_area_rect(tree.get_root().get_first_child(), 0).get_center())
	candidates_tab.pressed.emit()
	await wait_frames(4)
	await table_click(tree, third, false, true)
	verify(picked_ids(tree).size() == 1, "Shift-click starts at a visible applicant")
	await table_click(tree, first, false, true)
	verify(picked_ids(tree).size() == 3, "new range after switching staff views")
	var group = picked_ids(tree)
	var active = tree.get_selected().get_metadata(0)
	var link = visible_button("View in Wiki")
	verify(link != null, "applicant Wiki link")
	if link:
		link.pressed.emit()
		await wait_frames(6)
		var search = panel_named("World Wiki").find_children("*", "LineEdit", true, false).filter(func(l): return l.is_visible_in_tree() and l.placeholder_text.begins_with("Search the wiki"))[0]
		search.grab_focus()
		search.text = "applicant"
		await key(KEY_A, true)
		verify(search.get_selected_text() == "applicant" and picked_ids(tree) == group, "Ctrl+A stays in Wiki search")
		search.clear()
		employees_tab.pressed.emit()
		await wait_frames(4)
		tree.column_title_clicked.emit(3, MOUSE_BUTTON_LEFT)
		verify(tree.get_column_title(3) != "Daily pay", "changed employee sort while Wiki is open")
		var back = visible_button("Back to Staff")
		verify(back != null, "return from applicant profile")
		if back:
			back.pressed.emit()
			await wait_frames(6)
			verify(tree.get_column_title(3) == "Daily pay" and tree.get_root().get_children().map(func(row): return row.get_metadata(0)) == original, "Back restores applicant sort")
			verify(candidates_tab.button_pressed and not employees_tab.button_pressed and tree.get_selected().get_metadata(0) == active and picked_ids(tree) == group, "Back restores applicant group and active person")
			await table_click(tree, first, false, true)
			verify(picked_ids(tree) == group, "Back restores Shift-click anchor")
	await key(KEY_A, true)
	verify(picked_ids(tree).size() == tree.get_root().get_child_count(), "Ctrl+A returns to Staff")
	await table_click(tree, first, false, true)
	verify(picked_ids(tree).size() == 1, "Shift-click resets select all without a range anchor")
	await table_click(tree, first)

func loan_actions():
	await key(KEY_F)
	var money = panel_named("Money")
	var lists = money.find_children("*", "Tree", true, false)
	for row in lists[0].get_root().get_children():
		if row.get_text(0) == "Store loans": row.select(0)
	await wait_frames(6)
	var loans = lists.filter(func(t): return t.is_visible_in_tree() and t.get_column_title(0) == "Buyer")
	verify(loans.size() == 1, "open populated loans")
	if loans.size() != 1: return
	var tree = loans[0]
	var loan_grips = money.find_children("VerticalResizeGrip", "Control", true, false).filter(func(g): return g.is_visible_in_tree())
	verify(loan_grips.size() == 1, "borrower list has a height grip")
	if loan_grips.size() == 1:
		var grip = loan_grips[0]
		var initial = tree.size.y
		var pane = grip.get_parent()
		while not pane is ScrollContainer:
			pane = pane.get_parent()
		for dy in [-30, 60, -30]:
			pane.ensure_control_visible(grip)
			await wait_frames(4)
			var before = tree.size.y
			await table_click(grip, grip.size / 2, false, false, MOUSE_BUTTON_LEFT, 0, dy)
			verify(absf(tree.size.y - before - dy) <= 1, "borrower list height changes by " + str(dy))
		verify(absf(tree.size.y - initial) <= 1, "restore borrower list height")
	var filter = money.find_children("*", "OptionButton", true, false).filter(func(b): return b.get_item_text(0) == "All loans")[0]
	filter.select(1)
	filter.item_selected.emit(1)
	await wait_frames(5)
	var borrower = tree.get_root().get_first_child()
	var name = borrower.get_text(0)
	var id = borrower.get_metadata(0)
	borrower.select(0)
	tree.grab_focus()
	await key(KEY_A, true)
	var group = picked_ids(tree)
	verify(group.size() > 1, "select behind borrowers")
	for prefix in ["Order repo", "Write off", "Sell note"]:
		var actions = money.find_children("*", "Button", true, false).filter(func(b): return b.is_visible_in_tree() and b.text.begins_with(prefix))
		verify(actions.size() == 1, "available loan action " + prefix)
		if actions.size() != 1: continue
		actions[0].pressed.emit()
		await wait_frames(4)
		var dialogs = root.find_children("*", "ConfirmationDialog", true, false).filter(func(d): return d.visible)
		verify(dialogs.size() == 1 and dialogs[0].dialog_text.contains(name) and dialogs[0].dialog_text.contains("Balance owed: $"), "individual loan confirmation " + prefix)
		for dialog in dialogs:
			dialog.canceled.emit()
			dialog.hide()
		await wait_frames(4)
		verify(picked_ids(tree) == group and tree.get_selected().get_metadata(0) == id, "cancel keeps loan selection " + prefix)
	visible_button("Change terms").pressed.emit()
	await wait_frames(6)
	filter.select(3)
	filter.item_selected.emit(3)
	await wait_frames(5)
	verify(tree.get_selected() == null and visible_button("Write off…") == null and visible_button("Order repo now…") == null, "filtered borrower loses actions")
	var back = visible_button("Back to Money")
	verify(back != null, "terms return link")
	if back:
		back.pressed.emit()
		await wait_frames(6)
		verify(filter.selected == 1 and picked_ids(tree) == group and tree.get_selected() != null and tree.get_selected().get_metadata(0) == id, "Back restores loan filter and borrowers")
		var sale = money.find_children("*", "Button", true, false).filter(func(b): return b.is_visible_in_tree() and b.text.begins_with("Sell note"))
		if sale.size() == 1:
			sale[0].pressed.emit()
			await wait_frames(4)
			var confirm = root.find_children("*", "ConfirmationDialog", true, false).filter(func(d): return d.visible and d.dialog_text.contains("Sell this note"))
			verify(confirm.size() == 1, "note sale shows buyout decision")
			if confirm.size() == 1:
				confirm[0].confirmed.emit()
				confirm[0].hide()
				await create_timer(0.5).timeout
				group.erase(id)
				verify(picked_ids(tree) == group and tree.get_selected() == null and visible_button("Write off…") == null, "only confirmed borrower leaves overdue list")
	filter.select(0)
	filter.item_selected.emit(0)
	lists[0].get_root().get_first_child().select(0)
	await wait_frames(4)

func exercise():
	root.gui_release_focus()
	await key(KEY_X, true)
	var staff = panel_named("Staff")
	verify(not staff.is_visible_in_tree(), "close all")
	await key(KEY_H)
	await key(KEY_F)
	var money = panel_named("Money")
	var staff_tab = visible_button("Staff")
	var money_tab = visible_button("Money")
	verify(staff.is_visible_in_tree() and money.is_visible_in_tree(), "both Staff and Money open")
	verify(staff_tab != null and staff_tab.button_pressed and money_tab != null and money_tab.button_pressed, "both dock tabs underlined")
	if staff_tab:
		staff_tab.pressed.emit()
		await wait_frames(4)
		verify(not staff.is_visible_in_tree() and not staff_tab.button_pressed, "background dock tab closes Staff")
		verify(money.is_visible_in_tree() and money_tab and money_tab.button_pressed, "Money remains open after closing Staff")
	if money_tab:
		money_tab.pressed.emit()
		await wait_frames(4)
		verify(not money.is_visible_in_tree() and not money_tab.button_pressed, "frontmost dock tab closes Money")
	await key(KEY_H)
	verify(staff.is_visible_in_tree(), "open Staff")
	await key(KEY_A, true)
	var tree = staff.find_children("*", "Tree", true, false)[0]
	var rows = tree.get_root().get_children()
	var count = rows.filter(func(row): return is_equal_approx(row.get_custom_bg_color(0).a, 0.22)).size()
	verify(count == rows.size() and count > 0, "select all immediately after opening Staff")
	await drag_divider(staff, "Staff")
	staff.get_child(0).get_child(2).pressed.emit()
	await wait_frames(4)
	verify(not staff.get_child(2).visible, "roll up")
	await key(KEY_ESCAPE)
	await key(KEY_H)
	verify(staff.get_child(2).is_visible_in_tree(), "reopen rolled-up Staff")
	var employees_tab = staff.find_children("*", "Button", true, false).filter(func(b): return b.is_visible_in_tree() and b.text == "Your employees")[0]
	var candidates_tab = staff.find_children("*", "Button", true, false).filter(func(b): return b.is_visible_in_tree() and b.text == "People you can hire")[0]
	verify(employees_tab.button_pressed and not candidates_tab.button_pressed, "initial Staff sub-tab highlighted")
	candidates_tab.pressed.emit()
	await wait_frames(5)
	await staff_table_input(tree, employees_tab, candidates_tab)
	var interview = visible_button("Interview candidate")
	verify(interview != null, "applicant interview available")
	if interview:
		var applicant = tree.get_selected().get_text(0)
		interview.pressed.emit()
		await create_timer(0.4).timeout
		verify(not interview.is_visible_in_tree(), "interview reveals applicant skills")
		var first_row = tree.get_item_area_rect(tree.get_root().get_first_child(), 0).get_center()
		await table_click(tree, first_row)
		await table_click(tree, tree.get_item_area_rect(tree.get_root().get_children()[2], 0).get_center(), false, true)
		var batch = visible_button("Interview selected (2)")
		verify(batch != null, "skip the interviewed applicant in a group of three")
		if batch:
			batch.pressed.emit()
			await create_timer(0.4).timeout
			var batch_rows = tree.get_root().get_children()
			verify(batch_rows.slice(0, 3).all(func(r): return not r.get_text(2).begins_with("~")) and not batch.is_visible_in_tree(), "reveal all selected skills")
			verify(batch_rows.slice(3).all(func(r): return r.get_text(2).begins_with("~")), "leave unselected applicants alone")
			var hire = visible_button("Hire selected (3)…")
			verify(hire != null, "retain selected applicants for hiring")
			if hire:
				hire.pressed.emit()
				await wait_frames(4)
				var hire_dialogs = root.find_children("*", "ConfirmationDialog", true, false).filter(func(d): return d.visible and d.dialog_text.contains("Payroll increases"))
				verify(hire_dialogs.size() == 1, "group hire previews payroll")
				if hire_dialogs:
					hire_dialogs[0].canceled.emit()
					hire_dialogs[0].hide()
					await wait_frames(4)
					verify(tree.get_root().get_child_count() == batch_rows.size(), "cancel group hire")
		await table_click(tree, first_row)
		visible_button("Hire this person").pressed.emit()
		await create_timer(0.4).timeout
		employees_tab.pressed.emit()
		await wait_frames(5)
		var roster = tree.get_root().get_children()
		verify(roster.any(func(r): return r.get_text(0) == applicant), "hired candidate joins roster")
		verify(roster.size() == count + 1, "roster updates after hiring")
	await key(KEY_X, true)
	await loan_actions()
	await key(KEY_X, true)
	await key(KEY_Y)
	var report = panel_named("Analytics & Reports")
	var tabs = report.find_children("*", "TabContainer", true, false)[0]
	tabs.current_tab = 1
	await wait_frames(6)
	var grips = tabs.find_children("VerticalResizeGrip", "Control", true, false).filter(func(g): return g.is_visible_in_tree())
	var sheet_trees = tabs.find_children("*", "Tree", true, false).filter(func(t): return t.is_visible_in_tree())
	verify(grips.size() == 1 and sheet_trees.size() == 1, "analytics sheet vertical resize grip")
	if grips.size() == 1 and sheet_trees.size() == 1:
		var vgrip = grips[0]
		var sheet_tree = sheet_trees[0]
		var before_h = sheet_tree.custom_minimum_size.y
		var at = vgrip.get_global_transform_with_canvas() * (vgrip.size * 0.5)
		var press_up = InputEventMouseButton.new()
		press_up.button_index = MOUSE_BUTTON_LEFT
		press_up.pressed = true
		press_up.position = at
		root.push_input(press_up, true)
		var move_up = InputEventMouseMotion.new()
		move_up.button_mask = MOUSE_BUTTON_MASK_LEFT
		move_up.position = at + Vector2(0, -100)
		move_up.relative = Vector2(0, -100)
		root.push_input(move_up, true)
		var release_up = InputEventMouseButton.new()
		release_up.button_index = MOUSE_BUTTON_LEFT
		release_up.pressed = false
		release_up.position = at + Vector2(0, -100)
		root.push_input(release_up, true)
		await wait_frames(4)
		var after_short = sheet_tree.custom_minimum_size.y
		verify(after_short <= before_h - 95, "drag analytics table shorter")
		var mid_at = vgrip.get_global_transform_with_canvas() * (vgrip.size * 0.5)
		var press = InputEventMouseButton.new()
		press.button_index = MOUSE_BUTTON_LEFT
		press.pressed = true
		press.position = mid_at
		root.push_input(press, true)
		var move = InputEventMouseMotion.new()
		move.button_mask = MOUSE_BUTTON_MASK_LEFT
		move.position = mid_at + Vector2(0, 60)
		move.relative = Vector2(0, 60)
		root.push_input(move, true)
		var release = InputEventMouseButton.new()
		release.button_index = MOUSE_BUTTON_LEFT
		release.pressed = false
		release.position = mid_at + Vector2(0, 60)
		root.push_input(release, true)
		await wait_frames(4)
		verify(sheet_tree.custom_minimum_size.y >= after_short + 55, "drag analytics table taller")
		var reset_at = vgrip.get_global_transform_with_canvas() * (vgrip.size * 0.5)
		var hover_reset = InputEventMouseMotion.new()
		hover_reset.position = reset_at
		root.push_input(hover_reset, true)
		for click_idx in 2:
			var c_down = InputEventMouseButton.new()
			c_down.button_index = MOUSE_BUTTON_LEFT
			c_down.pressed = true
			c_down.double_click = click_idx == 1
			c_down.position = reset_at
			root.push_input(c_down, true)
			var c_up = InputEventMouseButton.new()
			c_up.button_index = MOUSE_BUTTON_LEFT
			c_up.pressed = false
			c_up.position = reset_at
			root.push_input(c_up, true)
		await wait_frames(4)
		verify(is_equal_approx(sheet_tree.custom_minimum_size.y, before_h), "double-click resets analytics table height")
	tabs.current_tab = 2
	await wait_frames(6)
	var deals = tabs.find_children("*", "Tree", true, false).filter(func(t): return t.get_column_title(0) == "Date")[0]
	var target = deals.get_root().get_child(5)
	var target_id = target.get_metadata(0)
	target.select(0)
	var search = tabs.find_children("*", "LineEdit", true, false).filter(func(e): return e.placeholder_text.begins_with("Search car"))[0]
	search.text = target.get_text(2)
	search.text_changed.emit(search.text)
	await wait_frames(6)
	verify(deals.get_selected() != null and deals.get_selected().get_metadata(0) == target_id, "same sale after filtering")
	tabs.current_tab = 4
	await wait_frames(6)
	var districts = null
	for list in report.find_children("*", "Tree", true, false):
		if list.is_visible_in_tree() and list.get_column_title(0) == "District":
			districts = list
			break
	verify(districts != null, "district report")
	if districts:
		var ids := {}
		for row in districts.get_root().get_children():
			ids[row.get_metadata(0)] = true
		verify(not ids.has(null) and ids.size() == districts.get_root().get_child_count(), "district IDs")
		districts.grab_focus()
		districts.get_root().get_first_child().select(0)
		await key(KEY_A, true)
		tabs.current_tab = 0
		await wait_frames(5)
		tabs.current_tab = 4
		await wait_frames(6)
		for row in districts.get_root().get_children():
			verify(is_equal_approx(row.get_custom_bg_color(0).a, 0.22), "district selection after refresh")
		verify(districts.get_selected() != null, "active district after refresh")
	await key(KEY_X, true)
	await key(KEY_P)
	var selling = visible_button("Selling")
	verify(selling != null, "selling policies available")
	if selling:
		selling.pressed.emit()
		await wait_frames(5)
		var discount = panel_named("Store policies").find_child("StaffDiscount", true, false)
		verify(discount != null and discount.value == 8, "default staff discount")
		if discount:
			discount.get_line_edit().grab_focus()
			await wait_frames(5)
			await key(KEY_UP)
			verify(discount.value == 9, "keyboard increment one")
			await key(KEY_DOWN, false, true)
			verify(discount.value == 4, "keyboard shift decrement five")
			await click_arrow(discount, true, true)
			verify(discount.value == 9, "mouse shift increment five")
			await click_arrow(discount, false, false)
			verify(discount.value == 8, "mouse decrement resets to one")
			discount.value = 4
			await wait_frames(4)
			visible_button("Reset staff discount").pressed.emit()
			await wait_frames(4)
			verify(discount.value == 8, "reset staff discount")
			discount.value = 0
			await wait_frames(4)
		var markdown = visible_button("Automatically lower prices on aging used cars")
		verify(markdown != null, "automatic markdown control")
		if markdown: markdown.button_pressed = true
		var sale_sections = panel_named("Store policies").find_children("*", "Button", true, false).filter(func(b): return b.text.ends_with("Automatic dealer sales"))
		verify(sale_sections.size() == 1, "automatic dealer sales section")
		if sale_sections.size() == 1:
			sale_sections[0].pressed.emit()
			await wait_frames(6)
			var enable_sale = visible_button("Enable automatic dealer sales")
			verify(enable_sale != null, "dealer sales start disabled")
			var display_floor = panel_named("Store policies").find_child("KeepUsedDisplay", true, false)
			verify(display_floor != null and display_floor.editable and display_floor.value == 0, "dealer display minimum starts disabled")
			if display_floor:
				display_floor.value = 12
				await wait_frames(4)
			if enable_sale:
				enable_sale.pressed.emit()
				await inspect_panel(panel_named("Store policies"), "dealer sales enabled")
				verify(display_floor and not display_floor.editable and display_floor.value == 12, "active policy preserves display minimum")
				verify(panel_named("Store policies").find_children("*", "Label", true, false).any(func(l): return l.is_visible_in_tree() and l.text.contains("Used cars available to shoppers now") and l.text.contains("after sales")), "dealer preview shows available stock before and after")
				var stop = visible_button("Stop automatic dealer sales")
				verify(stop != null, "dealer sales can be stopped")
				if stop: stop.pressed.emit()
				verify(display_floor and display_floor.editable and display_floor.value == 12, "display minimum editable after stopping")
			var review = visible_button("Review cars")
			verify(review != null, "dealer sale preview link")
			if review:
				review.pressed.emit()
				await wait_frames(6)
				var cars = panel_named("Your cars")
				verify(cars.is_visible_in_tree() and cars.find_children("*", "OptionButton", true, false).any(func(o): return o.text == "Dealer sale preview"), "open dealer review")
				for picker in cars.find_children("*", "OptionButton", true, false):
					if picker.text == "Dealer sale preview":
						picker.select(0)
						picker.item_selected.emit(0)
				await key(KEY_X, true)
				await key(KEY_P)
	var history = visible_button("View automation history")
	verify(history != null, "selling policies link to automation history")
	if history:
		history.pressed.emit()
		await wait_frames(6)
		var wiki = panel_named("World Wiki")
		verify(wiki.is_visible_in_tree() and wiki.find_children("*", "LineEdit", true, false).any(func(l): return l.text == "Inventory automation"), "open filtered automation history")
		verify(wiki.find_children("*", "Label", true, false).any(func(l): return l.is_visible_in_tree() and l.text.begins_with("0 results.")), "no automation history before first midnight")
		await drag_divider(wiki, "Wiki")
		await key(KEY_X, true)
		await key(KEY_P)
	var buying = visible_button("Buying")
	verify(buying != null, "buying policies available")
	if buying:
		buying.pressed.emit()
		await wait_frames(6)
		var buying_sellers = visible_button("Let salespeople buy from walk-in sellers")
		verify(buying_sellers != null and buying_sellers.button_pressed, "walk-in seller automation enabled")
		if buying_sellers:
			for enabled in [false, true]:
				buying_sellers.button_pressed = enabled
				await wait_frames(8)
				verify(buying_sellers.button_pressed == enabled, "walk-in buying setting " + str(enabled))
		var criteria = visible_button("Apply criteria to batch bids")
		var inspected = visible_button("Require inspection")
		verify(criteria != null and not criteria.button_pressed and inspected != null, "buying criteria default off")
		if criteria and inspected:
			criteria.button_pressed = true
			inspected.button_pressed = true
			await key(KEY_U)
			await create_timer(0.4).timeout
			var house = panel_named("Auction")
			var house_tabs := {}
			for b in house.find_children("*", "Button", true, false):
				if b.is_visible_in_tree() and b.text in ["Local", "Scrap yard", "Repo", "Salvage"]:
					house_tabs[b.text] = b
			for tab_name in ["Local", "Scrap yard", "Repo", "Salvage"]:
				verify(house_tabs.has(tab_name), "auction house tab " + tab_name)
			if house_tabs.has("Scrap yard"):
				house_tabs["Scrap yard"].pressed.emit()
				await inspect_panel(house, "scrap yard auction")
				var scrap_inspect = house.find_children("*", "Button", true, false).filter(func(b): return b.is_visible_in_tree() and b.text.begins_with("Inspect:"))
				verify(scrap_inspect.size() == 0, "scrap yard hides inspect button")
			if house_tabs.has("Repo"):
				house_tabs["Repo"].pressed.emit()
				await inspect_panel(house, "repo auction")
			if house_tabs.has("Salvage"):
				house_tabs["Salvage"].pressed.emit()
				await inspect_panel(house, "salvage auction")
			if house_tabs.has("Local"):
				house_tabs["Local"].pressed.emit()
				await wait_frames(4)
			var pending = house.find_children("*", "Button", true, false).filter(func(b): return b.is_visible_in_tree() and b.text.begins_with("Pick for inspection ("))
			verify(pending.size() == 1 and not pending[0].disabled, "uninspected candidates")
			if pending and not pending[0].disabled:
				pending[0].pressed.emit()
				await inspect_panel(house, "inspection required")
				var bid = visible_button("Bid on eligible cars")
				verify(bid != null and bid.disabled, "ineligible before inspection")
				var lots = house.find_children("*", "Tree", true, false).filter(func(t): return t.is_visible_in_tree())[0]
				var first_lot = lots.get_root().get_first_child()
				await table_click(lots, lots.get_item_area_rect(first_lot, 0).get_center())
				verify(picked_ids(lots).size() == 1, "plain click narrows auction inspection to one lot")
				var inspect = house.find_children("*", "Button", true, false).filter(func(b): return b.is_visible_in_tree() and b.text.begins_with("Inspect:"))
				verify(inspect.size() == 1, "individual report available")
				if inspect:
					inspect[0].pressed.emit()
					await create_timer(0.5).timeout
					var matches = house.find_children("*", "Button", true, false).filter(func(b): return b.is_visible_in_tree() and b.text.begins_with("Pick matches ("))
					verify(matches.size() == 1 and not matches[0].disabled, "inspected car now matches")
					if matches:
						matches[0].pressed.emit()
						await inspect_panel(house, "pick matches")
						var keep_cash = house.find_child("AuctionCashReserve", true, false)
						var keep_loan = house.find_child("AuctionLoanReserve", true, false)
						verify(keep_cash and keep_loan and keep_cash.value == 0 and keep_loan.value == 0, "auction reserves start at zero")
						if keep_cash and keep_loan:
							var available = not bid.disabled
							keep_cash.value = 999999999
							await inspect_panel(house, "auction fee reserve")
							verify(bid.disabled, "cash reserve blocks auction fees")
							keep_cash.value = 0
							keep_loan.value = 999999999
							await wait_frames(5)
							verify(bid.disabled, "loan reserve blocks opening bids")
							keep_loan.value = 0
							await wait_frames(5)
							verify(available and not bid.disabled, "auction eligibility restored after clearing reserves")
	await key(KEY_I)
	var inventory = panel_named("Your cars").find_children("*", "Tree", true, false)[0]
	var protect = null
	var protected_id = -1
	# The seeded lot includes factory-new cars, which never get this option.
	for item in inventory.get_root().get_children():
		item.select(0)
		inventory.item_selected.emit()
		await create_timer(0.4).timeout
		protect = visible_button("Skip automatic price cuts")
		if protect:
			protected_id = item.get_metadata(0)
			break
	verify(protect != null, "individual price protection")
	if protect:
		var unchecked_icon = protect.get_theme_icon("unchecked", "CheckBox")
		var checked_icon = protect.get_theme_icon("checked", "CheckBox")
		verify(unchecked_icon is ImageTexture and checked_icon is ImageTexture and unchecked_icon.get_size() == Vector2(18, 18) and checked_icon.get_size() == Vector2(18, 18), "custom checkbox icons loaded")
		var border_px = unchecked_icon.get_image().get_pixel(9, 1)
		var fill_px = checked_icon.get_image().get_pixel(3, 3)
		verify(border_px.get_luminance() > 0.5 and fill_px.r > 0.8, "checkbox unchecked border and checked fill contrast")
	verify(panel_named("Your cars").find_children("*", "Label", true, false).any(func(l): return l.is_visible_in_tree() and l.tooltip_text.begins_with("Staff can take up to $0 off asking")), "firm asking price in car details")
	if protect: protect.button_pressed = true
	var exclude = visible_button("Exclude from automatic dealer sales")
	verify(exclude != null, "individual dealer sale exemption")
	if exclude: exclude.button_pressed = true
	await create_timer(0.45).timeout
	verify(panel_named("Your cars").find_children("*", "Label", true, false).any(func(l): return l.is_visible_in_tree() and l.text.contains("Auto dealer sale (OFF) · Excluded for this car.") and l.text.contains("Auto price cut (ON) · Excluded for this car.")), "car details separate inactive sale from active cut protection")
	verify(visible_button("Midnight review") == null, "midnight review sub-screen removed")
	inventory.grab_focus()
	await key(KEY_A, true)
	await inspect_panel(panel_named("Your cars"), "hold versus dealer sale")
	var sale_review = visible_button("Review dealer sale…")
	verify(sale_review != null, "review selected dealer sale")
	verify(panel_named("Your cars").find_children("*", "Label", true, false).any(func(l): return l.is_visible_in_tree() and l.text.contains("Store cash after bills") and l.text.contains("principal due")), "compare holding and selling cash")
	if sale_review:
		var before_sale = inventory.get_root().get_child_count()
		sale_review.pressed.emit()
		await inspect_panel(panel_named("Your cars"), "dealer breakdown")
		var offers = panel_named("Your cars").find_children("*", "Tree", true, false).filter(func(t): return t.is_visible_in_tree())
		var confirm_sale = visible_button("Confirm selection…")
		verify(offers.size() == 1 and confirm_sale != null, "dealer offer list and confirmation")
		if offers.size() != 1 or not confirm_sale: return
		var offer_rows = offers[0].get_root().get_children()
		for choice in ["No gross loss", "Positive cash"]:
			visible_button(choice).pressed.emit()
			for row in offer_rows:
				var eligible = row.get_meta("sort_value_4") >= 0 if choice == "No gross loss" else row.get_meta("sort_value_3") > 0
				verify(is_equal_approx(row.get_custom_bg_color(0).a, 0.22) == eligible, choice)
		var clear_offers = panel_named("Your cars").find_children("*", "Button", true, false).filter(func(b): return b.is_visible_in_tree() and b.text == "None")
		verify(clear_offers.size() == 1, "one clear button on dealer page")
		if clear_offers.size() == 1: clear_offers[0].pressed.emit()
		verify(confirm_sale.disabled, "empty sale disabled")
		verify(offer_rows.all(func(r): return not is_equal_approx(r.get_custom_bg_color(0).a, 0.22)), "clear every offer")
		offers[0].grab_focus()
		await key(KEY_A, true)
		verify(not confirm_sale.disabled and offer_rows.all(func(r): return is_equal_approx(r.get_custom_bg_color(0).a, 0.22)), "select all dealer offers")
		confirm_sale.pressed.emit()
		await wait_frames(4)
		var dialogs = root.find_children("*", "ConfirmationDialog", true, false).filter(func(d): return d.visible and d.dialog_text.contains("Loan payoff"))
		verify(dialogs.size() == 1, "manual sale confirmation shows payoff")
		if dialogs.size() == 1:
			dialogs[0].canceled.emit()
			dialogs[0].hide()
			await wait_frames(5)
			visible_button("Back to cars").pressed.emit()
			await wait_frames(4)
			verify(inventory.get_root().get_child_count() == before_sale, "cancel preserves stock")
	var protections = visible_button("Protections ▾")
	verify(protections != null, "bulk protection menu")
	if protections:
		protections.pressed.emit()
		await wait_frames(4)
		var applied = false
		for menu in root.find_children("*", "PopupMenu", true, false):
			if not menu.visible: continue
			for i in menu.item_count:
				if menu.get_item_text(i).begins_with("Protect from both"):
					menu.id_pressed.emit(menu.get_item_id(i))
					applied = true
					break
		verify(applied, "protect all used stock")
		await wait_frames(4)
		var filters = panel_named("Your cars").find_children("*", "OptionButton", true, false).filter(func(o): return o.text == "All stock")
		verify(filters.size() == 1, "stock filters available")
		if filters.size() == 1:
			var filter = filters[0]
			var total = inventory.get_root().get_child_count()
			for caption in ["Protected stock", "Price cut preview", "Long time in stock", "All stock"]:
				for i in filter.item_count:
					if filter.get_item_text(i) == caption:
						filter.select(i)
						filter.item_selected.emit(i)
						break
				await inspect_panel(panel_named("Your cars"), caption)
				verify(filter.text == caption, "open " + caption)
				var shown = inventory.get_root().get_child_count()
				if caption == "Protected stock": verify(shown > 1 and shown < total, "factory cars excluded from protection")
				if caption == "Price cut preview": verify(shown == 0, "protected cars skip markdown review")
				if caption == "All stock": verify(shown == total, "all stock restored")
	await key(KEY_F, true)
	var edit = root.gui_get_focus_owner()
	verify(edit is LineEdit, "search Cars")
	if edit is LineEdit:
		edit.text = "find"
		await key(KEY_A, true)
		verify(edit.get_selected_text() == "find", "search field keeps Ctrl+A")
		edit.release_focus()
		edit.text = "no_such_inventory_car"
		edit.text_changed.emit(edit.text)
		await wait_frames(5)
		verify(inventory.get_root().get_child_count() == 0, "empty inventory search shows no rows")
		edit.text = ""
		edit.text_changed.emit("")
		await wait_frames(5)
	await key(KEY_X, true)
	await key(KEY_F)
	var upcoming = visible_button("Review upcoming bills")
	verify(upcoming != null, "upcoming bills shortcut")
	if upcoming:
		upcoming.pressed.emit()
		await wait_frames(6)
		var schedules = panel_named("Money").find_children("*", "Tree", true, false).filter(func(t): return t.is_visible_in_tree() and t.columns == 7)
		verify(schedules.size() == 1 and schedules[0].get_root().get_child_count() == 7, "seven daily bills")
		if schedules.size() == 1:
			schedules[0].grab_focus()
			await key(KEY_A, true)
			verify(schedules[0].get_root().get_children().all(func(r): return is_equal_approx(r.get_custom_bg_color(0).a, 0.22)), "select all upcoming bills")
		var due = visible_button("Review cars with principal due")
		verify(due != null, "principal review link")
		if due:
			due.pressed.emit()
			await wait_frames(6)
			verify(panel_named("Your cars").find_children("*", "OptionButton", true, false).any(func(o): return o.text == "Principal due in 7d"), "upcoming principal filter")
	await key(KEY_X, true)
	await key(KEY_B)
	verify(visible_button("BUILD").button_pressed, "enter Build")
	check_edges()
	await key(KEY_B)
	verify(visible_button("LIVE").button_pressed, "return to Live")
	await key(KEY_ESCAPE)
	var save = visible_button("Save game")
	verify(save != null, "open game menu")
	if save:
		var menu_pan = panel_named("Game").find_children("*", "CheckBox", true, false)[0]
		visible_button("Settings").pressed.emit()
		await wait_frames(5)
		var setting = panel_named("Settings").find_children("*", "CheckBox", true, false).filter(func(b): return b.text == menu_pan.text)[0]
		setting.button_pressed = not setting.button_pressed
		verify(menu_pan.button_pressed == setting.button_pressed, "sync camera setting")
		await key(KEY_ESCAPE)
		var main_menu_btn = visible_button("Main menu")
		verify(main_menu_btn != null, "game menu has Main menu")
		if main_menu_btn:
			main_menu_btn.pressed.emit()
			await wait_frames(4)
			var leave_dialogs = root.find_children("*", "ConfirmationDialog", true, false).filter(func(d): return d.visible and d.title == "Return to main menu")
			verify(leave_dialogs.size() == 1, "main menu opens leave confirmation")
			if leave_dialogs.size() == 1:
				var dlg = leave_dialogs[0]
				var btns = dlg.find_children("*", "Button", true, false).map(func(b): return b.text)
				verify("Save & main menu" in btns and "Main menu without saving" in btns and "Cancel" in btns, "leave dialog has save, skip-save, and cancel")
				dlg.get_cancel_button().pressed.emit()
				await wait_frames(4)
				verify(not is_instance_valid(dlg) or not dlg.visible, "cancel closes leave dialog")
		save.pressed.emit()
		await wait_frames(6)
		var field = panel_named("Save game").find_children("*", "LineEdit", true, false)[0]
		field.text = "bad/name"
		field.text_changed.emit(field.text)
		verify(visible_button("Save").disabled, "invalid save name")
		field.text = "UI audit"
		field.text_changed.emit(field.text)
		visible_button("Save").pressed.emit()
		await wait_frames(6)
		verify(FileAccess.file_exists("user://saves/UI audit.json"), "manual save")
		field.text = "UI audit temp"
		field.text_changed.emit(field.text)
		visible_button("Save").pressed.emit()
		await wait_frames(6)
		verify(FileAccess.file_exists("user://saves/UI audit temp.json"), "second manual save")
		var save_tree = panel_named("Save game").find_children("*", "Tree", true, false)[0]
		var save_names = save_tree.get_root().get_children().map(func(r): return r.get_text(0))
		verify("UI audit" in save_names and "UI audit temp" in save_names, "save manager lists both saves")
		for r in save_tree.get_root().get_children():
			if r.get_text(0) == "UI audit temp":
				r.select(0)
				save_tree.item_selected.emit()
				break
		await wait_frames(4)
		var del_btn = visible_button("Delete")
		verify(del_btn != null and not del_btn.disabled, "delete button enabled for selected save")
		if del_btn and not del_btn.disabled:
			del_btn.pressed.emit()
			await wait_frames(4)
			var del_dialogs = root.find_children("*", "ConfirmationDialog", true, false).filter(func(d): return d.visible and d.dialog_text.contains("UI audit temp"))
			verify(del_dialogs.size() == 1, "delete save asks confirmation")
			if del_dialogs.size() == 1:
				del_dialogs[0].confirmed.emit()
				del_dialogs[0].hide()
				await wait_frames(6)
			verify(not FileAccess.file_exists("user://saves/UI audit temp.json") and FileAccess.file_exists("user://saves/UI audit.json"), "delete removes only selected save")
	await key(KEY_X, true)
	await key(KEY_F5)
	verify(FileAccess.file_exists("user://saves/quicksave.json"), "quicksave")
	var saved = JSON.parse_string(FileAccess.get_file_as_string("user://saves/quicksave.json"))
	if saved is Dictionary:
		verify(not saved.rules.autoWholesale.enabled and saved.extra.cars.any(func(c): return c.id == protected_id and c.get("skipAutoWholesale", false)), "save dealer sale exemption and disabled policy")
		verify(saved.rules.autoWholesale.get("keepOnDisplay", 0) == 12, "save used display minimum")
		verify(saved.rules.get("staffDiscountPercent", -1) == 0, "save firm asking price")
		verify(saved.extra.cars.filter(func(c): return c.get("skipMarkdowns", false) and c.get("skipAutoWholesale", false) and not c.isFactoryNew).size() > 1, "save bulk protections")
		verify(saved.rules.auctionBuying.enabled and saved.rules.auctionBuying.requireInspection, "save buying criteria")
		verify(saved.rules.markdowns.enabled, "save markdown policy")
		# Seed demand in this isolated quicksave. Preserve raw 64-bit RNG values.
		var raw = FileAccess.get_file_as_string("user://saves/quicksave.json")
		var activity = [{"day": int(saved.clock.tick / 14400), "category": "engine", "requests": 4, "shortages": 3, "installed": 1, "longestWait": 2}]
		verify(raw.contains('"activity":[]'), "empty shop history before demand fixture")
		if raw.contains('"activity":[]'):
			var file = FileAccess.open("user://saves/quicksave.json", FileAccess.WRITE)
			file.store_string(raw.replace('"activity":[]', '"activity":' + JSON.stringify(activity)))
			file.close()
		verify(saved.extra.cars.any(func(c): return c.id == protected_id and not c.isFactoryNew and c.get("skipMarkdowns", false)), "save protected used car")
	else:
		verify(false, "read quicksave")
	await key(KEY_H)
	await key(KEY_F9)
	verify(not staff.is_visible_in_tree(), "quickload replaces session")
	await key(KEY_H)
	verify(tree.get_root().get_child_count() == count + 1, "quickload restores hire")
	for row in tree.get_root().get_children():
		verify(not is_equal_approx(row.get_custom_bg_color(0).a, 0.22), "clear selections on load")
	await key(KEY_X, true)
	await key(KEY_M)
	var market = panel_named("Market")
	var tab = visible_button("Parts and stock")
	verify(tab != null, "market after quickload")
	if tab:
		tab.pressed.emit()
		await wait_frames(5)
		var parts = market.find_children("*", "Tree", true, false)[0]
		for row in parts.get_root().get_children():
			if row.get_metadata(0) == "engine":
				row.select(0)
				break
		for button in market.find_children("*", "Button", true, false):
			if button.text.ends_with("Automatic parts orders"):
				button.pressed.emit()
				break
		await inspect_panel(market, "loaded shortages")
		var use_peak = visible_button("Use peak daily demand · 4")
		verify(use_peak != null and not use_peak.disabled, "peak demand available after load")
		if use_peak:
			use_peak.pressed.emit()
			await wait_frames(5)
			verify(market.find_child("StockTarget", true, false).value == 4 and visible_button("Enable automatic orders") != null, "apply peak without enabling spending")
		parts.grab_focus()
		await key(KEY_A, true)
		var qty = market.find_child("PartsOrderUnits", true, false)
		verify(qty != null and picked_ids(parts).size() > 1, "select several parts for a manual order")
		if qty and qty.max_value >= 1:
			qty.value = 1
			await wait_frames(4)
			verify(parts.get_root().get_children().all(func(r): return r.get_text(3) == "1"), "order one of every selected part")
			qty.value = 0
			await wait_frames(4)
			verify(parts.get_root().get_children().all(func(r): return r.get_text(3) == ""), "clear selected order lines")
		await inspect_panel(market, "batch stock targets")
		var batch = market.find_child("BatchStockTarget", true, false)
		var review = visible_button("Review target changes")
		verify(review != null and batch.is_visible_in_tree(), "Ctrl+A opens bulk target controls")
		if review:
			batch.value = 2
			await wait_frames(4)
			verify(visible_button("Enable automatic orders").disabled, "pending targets cannot enable purchases")
			for accept in [false, true]:
				review.pressed.emit()
				await wait_frames(4)
				var dialogs = root.find_children("*", "ConfirmationDialog", true, false).filter(func(d): return d.visible and d.dialog_text.contains("Automatic orders will stay off"))
				verify(dialogs.size() == 1, "review selected targets")
				if dialogs.size() != 1: return
				var dialog = dialogs[0]
				verify(dialog.dialog_text.contains("4 → 2") and dialog.dialog_text.contains("0 → 2"), "preview old and new targets")
				if accept: dialog.confirmed.emit()
				else: dialog.canceled.emit()
				dialog.hide()
				await wait_frames(5)
				verify(market.find_child("StockTarget", true, false).value == (2 if accept else 4), "confirm or cancel batch")
			verify(not visible_button("Enable automatic orders").disabled, "committed targets keep orders off")
			parts.grab_focus()
			await key(KEY_A, true)
			var peaks = visible_button("Use each type’s peak demand")
			verify(peaks != null, "use per-category peaks")
			if peaks:
				peaks.button_pressed = true
				await wait_frames(4)
				review.pressed.emit()
				await wait_frames(4)
				var dialogs = root.find_children("*", "ConfirmationDialog", true, false).filter(func(d): return d.visible)
				verify(dialogs.size() == 1 and dialogs[0].dialog_text.contains("2 → 4") and not dialogs[0].dialog_text.contains("2 → 0"), "peak mode preserves missing history")
				if dialogs.size() == 1:
					dialogs[0].canceled.emit()
					dialogs[0].hide()

func shop_quote(panel):
	for label in panel.find_children("*", "Label", true, false):
		if label.is_visible_in_tree() and label.text.begins_with("Remaining work and cleaning"):
			return label.text
	return ""

func audit_queue(shop, mechanic):
	var actions = "Queue actions ▾"
	var tree = shop.find_children("*", "Tree", true, false).filter(func(t): return t.is_visible_in_tree())[0]
	var size_before = tree.get_root().get_child_count()
	var mechanics = range(tree.columns).filter(func(i): return tree.get_column_title(i) == "Mechanic")
	verify(mechanics.size() == 1 and tree.get_root().get_children().any(func(row): return row.get_text(mechanics[0]) == mechanic and row.get_tooltip_text(mechanics[0]).begins_with("Reserved for")), "mechanic column shows reservation")
	verify(await choose_menu(actions, "Pick 2 in line"), "pick the waiting line")
	var waiting = tree.get_root().get_children().filter(func(r): return is_equal_approx(r.get_custom_bg_color(0).a, 0.22))
	verify(waiting.size() == 2, "line excludes started work")
	if waiting.size() != 2: return
	var remove_group = visible_button("Take 2 selected out of line…")
	verify(remove_group != null, "repair details use both waiting jobs")
	if remove_group:
		remove_group.pressed.emit()
		await wait_frames(3)
		var removal = root.find_children("*", "ConfirmationDialog", true, false).filter(func(d): return d.visible and d.dialog_text.contains("Cancel repairs for 2 cars"))
		verify(removal.size() == 1, "review selected repair removal")
		if removal:
			removal[0].canceled.emit()
			removal[0].hide()
			await wait_frames(4)
			verify(picked_ids(tree).size() == 2 and tree.get_root().get_child_count() == size_before, "canceled group removal keeps both jobs")
	var target = waiting[0].get_metadata(0)
	var other = waiting[1].get_metadata(0)
	var click = InputEventMouseButton.new()
	click.button_index = MOUSE_BUTTON_LEFT
	click.pressed = true
	click.position = tree.get_item_area_rect(waiting[0], 0).get_center()
	tree.gui_input.emit(click)
	await wait_frames(4)
	for accept in [false, true]:
		verify(await choose_menu(actions, "Take 1 selected"), "cancel only selected job")
		var dialogs = root.find_children("*", "ConfirmationDialog", true, false).filter(func(d): return d.visible and d.dialog_text.contains("Cancel repairs for 1 car"))
		verify(dialogs.size() == 1, "confirm queue removal")
		if dialogs.size() != 1: return
		if accept: dialogs[0].confirmed.emit()
		else: dialogs[0].canceled.emit()
		dialogs[0].hide()
		await wait_frames(5)
		var remaining = tree.get_root().get_children().map(func(row): return row.get_metadata(0))
		verify(remaining.size() == size_before - int(accept) and other in remaining and (target in remaining) != accept, "queue removal scope")
	verify(await choose_menu(actions, "Clear waiting line (1)"), "clear line with no picks")
	var clear_dialogs = root.find_children("*", "ConfirmationDialog", true, false).filter(func(d): return d.visible and d.dialog_text.contains("Cancel repairs for 1 car"))
	verify(clear_dialogs.size() == 1, "confirm full line removal")
	if clear_dialogs.size() == 1:
		clear_dialogs[0].confirmed.emit()
		clear_dialogs[0].hide()
		await wait_frames(5)
		verify(tree.get_root().get_child_count() == size_before - 2 and tree.get_root().get_children().all(func(row): return row.get_metadata(0) != other), "clear line leaves started jobs untouched")
	verify(await choose_menu(actions, "Pick 2 pending approval"), "select approval delay")
	verify(visible_button("Assign mechanic to 2 jobs") != null, "assign both pending jobs")
	verify(await choose_menu(actions, "Pick 1 reserved for"), "find reserved job")
	verify(visible_button("Assign mechanic to 1 job") != null, "reservation selection")
	verify(await choose_menu(actions, "Pick 2 pending approval"), "select plans to balance")
	for accept in [false, true]:
		verify(await choose_menu("Assign mechanic to 2 jobs", "Balance selected jobs"), "review balanced labor")
		var balance = root.find_children("*", "ConfirmationDialog", true, false).filter(func(d): return d.visible and d.dialog_text.contains("Balance 2 jobs") and d.dialog_text.contains(" → "))
		verify(balance.size() == 1, "review workload change before reserving")
		if balance.size() != 1: break
		if accept: balance[0].confirmed.emit()
		else: balance[0].canceled.emit()
		balance[0].hide()
		await wait_frames(5)
		var reserved = tree.get_root().get_children().filter(func(row): return row.get_tooltip_text(mechanics[0]).begins_with("Reserved for"))
		verify(reserved.size() == 1 + int(accept), "balance changes reservations only on confirmation")
	verify(await choose_menu(actions, "Clear picks"), "reset queue selection")

func audit_shop():
	root.content_scale_size = Vector2i(1600, 900)
	change_scene_to_file("res://scenes/Main.tscn")
	await wait_frames(45)
	var shop = panel_named("Repairs")
	verify(shop != null and shop.is_visible_in_tree(), "repair shop opens")
	if not shop: return
	for scale in [1.0, 1.2]:
		root.content_scale_factor = scale
		await inspect_panel(shop, "repair decision at " + str(scale))
		verify(shop_quote(shop) != "", "remaining cost shown")
		verify(shop.find_children("*", "Label", true, false).any(func(l): return l.is_visible_in_tree() and l.text.begins_with("Repair advantage")), "repair comparison")
	var before = shop_quote(shop)
	var split = shop.find_children("*", "HSplitContainer", true, false)[0]
	var details = split.get_child(1)
	var old_width = details.size.x
	split.split_offsets = PackedInt32Array([-1])
	await inspect_panel(shop, "narrow repair details")
	verify(details.size.x < old_width and details.size.x >= details.custom_minimum_size.x, "repair divider respects minimum")
	var assign = visible_button("Assign mechanic to 1 job")
	verify(assign != null, "assign pending repair")
	if assign:
		assign.pressed.emit()
		await wait_frames(4)
		var menus = root.find_children("*", "PopupMenu", true, false).filter(func(m): return m.visible and m.item_count > 1 and m.get_item_text(0) == "Any mechanic")
		verify(menus.size() == 1, "mechanic choices")
		if menus.size() == 1:
			var menu = menus[0]
			var choice = menu.get_item_text(1)
			verify(choice.contains("Labor ") and choice.contains(" → "), "current and projected mechanic labor")
			verify(choice.contains("Heading to post") or choice.contains("Waiting for work"), "current mechanic activity")
			menu.id_pressed.emit(1)
			await wait_frames(6)
			verify(shop.find_children("*", "Label", true, false).any(func(l): return l.is_visible_in_tree() and l.text.contains("Reserved for " + choice.get_slice(" · ", 0))), "selected mechanic displayed")
			await inspect_panel(shop, "reserved mechanic")
			await audit_queue(shop, choice.get_slice(" · ", 0))
	var compare = visible_button("Compare")
	verify(compare != null, "compare repair methods")
	if compare:
		compare.pressed.emit()
		await inspect_panel(shop, "method comparison in narrow repair details")
		verify(shop_quote(shop) == before, "preview leaves plan untouched")
		var comparison_text = shop.find_children("*", "Label", true, false).filter(func(l): return l.is_visible_in_tree()).map(func(l): return l.text)
		verify(comparison_text.any(func(t): return t.begins_with("Sale terms · ")), "repair comparison shows coverage")
		verify("Health 48–74/100" in comparison_text and "Health 85/100" in comparison_text and "Health 100/100" in comparison_text, "repair quality by method")
		verify("Left as-is" in comparison_text and comparison_text.any(func(t): return t.contains("Wear claims") or t.contains("% comeback risk")), "skip and warranty tradeoffs")
		var methods = shop.find_children("*", "Button", true, false).filter(func(b): return b.is_visible_in_tree() and not b is OptionButton and b.text in ["Best parts", "Skip repair", "Cheap part", "Used part", "Quick patch", "Bulletproof", "Rebuilt part"])
		verify(methods.size() >= 4 and methods.filter(func(b): return b.disabled).size() == 1, "current method marked")
		var original = methods.filter(func(b): return b.disabled)[0].text
		var other = methods.filter(func(b): return b.text == ("Best parts" if original == "Skip repair" else "Skip repair"))[0]
		other.pressed.emit()
		await wait_frames(6)
		verify(shop_quote(shop) != before, "comparison applies a method")
		var restore = shop.find_children("*", "Button", true, false).filter(func(b): return b.is_visible_in_tree() and not b is OptionButton and b.text == original)[0]
		restore.pressed.emit()
		await wait_frames(6)
		verify(shop_quote(shop) == before, "restoring original method restores quote")
		visible_button("Hide options").pressed.emit()
		await wait_frames(6)
	var changed = false
	for picker in shop.find_children("*", "OptionButton", true, false):
		if not picker.is_visible_in_tree() or not picker.get_parent() is HBoxContainer: continue
		for i in picker.item_count:
			if picker.get_item_text(i) == ("Best parts" if picker.text == "Skip repair" else "Skip repair"):
				picker.select(i)
				picker.item_selected.emit(i)
				changed = true
				break
		if changed: break
	await wait_frames(12)
	verify(changed and shop_quote(shop) != "" and shop_quote(shop) != before, "changing a method refreshes costs")
	var sale = visible_button("Sell to dealer…")
	verify(sale != null, "pending repair dealer sale")
	if sale:
		sale.pressed.emit()
		await wait_frames(4)
		var dialogs = root.find_children("*", "ConfirmationDialog", true, false).filter(func(d): return d.visible and d.dialog_text.contains("cash after payoff"))
		verify(dialogs.size() == 1, "dealer sale requires confirmation")
		if dialogs.size() == 1:
			dialogs[0].canceled.emit()
			dialogs[0].hide()
			await wait_frames(4)
			verify(visible_button("Approve repairs") != null, "cancel keeps repair pending")
	var batch = visible_button("Review approvals…")
	verify(batch != null, "approval review available")
	if not batch: return
	batch.pressed.emit()
	await inspect_panel(shop, "repair batch review")
	var budget = shop.find_child("RepairBudget", true, false)
	var reserve = shop.find_child("RepairReserve", true, false)
	var approve_batch = visible_button("Approve picked…")
	var plans = shop.find_children("*", "Tree", true, false).filter(func(t): return t.is_visible_in_tree())
	verify(budget and reserve and approve_batch and plans.size() == 1, "repair limits and pending plans")
	if not budget or not reserve or not approve_batch or plans.size() != 1: return
	var original_limit = budget.value
	visible_button("Pick all plans").pressed.emit()
	verify(original_limit > 0 and not approve_batch.disabled, "batch budget covers displayed plans")
	budget.value = 0
	verify(approve_batch.disabled, "batch budget blocks overspend")
	visible_button("Fit budget").pressed.emit()
	verify(budget.value == 0 and plans[0].get_root().get_children().all(func(r): return r.get_meta("sort_value_2") == 0 or not is_equal_approx(r.get_custom_bg_color(0).a, 0.22)), "zero budget excludes paid work")
	budget.value = original_limit
	plans[0].grab_focus()
	await key(KEY_A, true)
	verify(not approve_batch.disabled, "select all pending plans")
	reserve.value = 999999999
	verify(approve_batch.disabled, "cash reserve blocks batch")
	reserve.value = 0
	approve_batch.pressed.emit()
	await wait_frames(4)
	var approval_dialogs = root.find_children("*", "ConfirmationDialog", true, false).filter(func(d): return d.visible and d.dialog_text.contains("Max cost"))
	verify(approval_dialogs.size() == 1, "batch requires confirmation")
	if approval_dialogs.size() == 1:
		approval_dialogs[0].canceled.emit()
		approval_dialogs[0].hide()
		await wait_frames(4)
		visible_button("Back to repairs").pressed.emit()
		await wait_frames(5)
		verify(visible_button("Approve repairs") != null, "cancel batch keeps job pending")
		var queue = shop.find_children("*", "Tree", true, false).filter(func(t): return t.is_visible_in_tree())[0]
		var click = InputEventMouseButton.new()
		click.button_index = MOUSE_BUTTON_LEFT
		click.pressed = true
		click.position = queue.get_item_area_rect(queue.get_root().get_first_child(), 0).get_center()
		queue.gui_input.emit(click)
		await wait_frames(4)
		batch.pressed.emit()
		await wait_frames(6)
		var rows = plans[0].get_root().get_children()
		var picked = rows.filter(func(r): return is_equal_approx(r.get_custom_bg_color(0).a, 0.22))
		verify(rows.size() >= 2 and picked.size() == 1, "batch starts from one picked queue job")
		if picked.size() != 1: return
		var picked_id = picked[0].get_metadata(0)
		var count = rows.size()
		approve_batch.pressed.emit()
		await wait_frames(4)
		var dialogs = root.find_children("*", "ConfirmationDialog", true, false).filter(func(d): return d.visible and d.dialog_text.contains("Approve 1 repair"))
		verify(dialogs.size() == 1, "one plan confirmed")
		if dialogs.size() != 1: return
		dialogs[0].confirmed.emit()
		dialogs[0].hide()
		await wait_frames(8)
		batch.pressed.emit()
		await wait_frames(6)
		var remaining = plans[0].get_root().get_children()
		verify(remaining.size() == count - 1 and remaining.all(func(r): return r.get_metadata(0) != picked_id), "only reviewed car approved")
		var pending_ids = remaining.map(func(r): return str(r.get_metadata(0)))
		visible_button("Back to repairs").pressed.emit()
		await wait_frames(5)
		await key(KEY_I)
		var cars_panel = panel_named("Your cars")
		verify(cars_panel != null and cars_panel.is_visible_in_tree(), "open Cars during repair review")
		if not cars_panel: return
		var stock_filters = cars_panel.find_children("*", "OptionButton", true, false).filter(func(o): return o.text == "All stock")
		verify(stock_filters.size() == 1, "repair stock filters available")
		if stock_filters.size() != 1: return
		var stock_filter = stock_filters[0]
		var inventory = cars_panel.find_children("*", "Tree", true, false)[0]
		for caption in ["In the shop", "Waiting for parts", "Needs repair OK"]:
			for i in stock_filter.item_count:
				if stock_filter.get_item_text(i) == caption:
					stock_filter.select(i)
					stock_filter.item_selected.emit(i)
					break
			await inspect_panel(cars_panel, caption)
			verify(stock_filter.text == caption, "stock filter " + caption)
			var ids = inventory.get_root().get_children().map(func(r): return str(r.get_metadata(0)))
			if caption == "In the shop":
				verify(picked_id in ids and pending_ids.all(func(id): return id in ids), "shop includes queued and pending cars")
			if caption == "Needs repair OK":
				verify(ids.size() == pending_ids.size() and pending_ids.all(func(id): return id in ids), "approval filter matches repair review")
				verify(visible_button("Choose repairs") != null, "pending car links to Repairs")
				verify(cars_panel.find_children("*", "Label", true, false).any(func(l): return l.is_visible_in_tree() and l.text.contains("including cleaning · Repair advantage")), "pending repair estimate in Cars")
				var checks_found = 0
				for column in inventory.columns:
					if inventory.get_column_title(column) in ["Auto dealer sale", "Auto price cut"]:
						checks_found += 1
						verify(inventory.get_root().get_children().all(func(row): return row.get_text(column).ends_with("In repairs") and row.get_tooltip_text(column).contains("Waiting for approval")), "blocked repair stock shows reason")
				verify(checks_found == 2, "saved inventory review columns")
				var floors = range(inventory.columns).filter(func(i): return inventory.get_column_title(i) == "Staff minimum")
				verify(floors.size() == 1 and inventory.get_root().get_children().all(func(row): return row.get_text(floors[0]).begins_with("$") and row.get_tooltip_text(floors[0]).contains("Maximum discount")), "staff minimum in inventory table")

func audit_bulk():
	root.size = Vector2i(1600, 900)
	root.content_scale_size = Vector2i(1600, 900)
	change_scene_to_file("res://scenes/Main.tscn")
	await wait_frames(55)
	var panel = panel_named("Market")
	visible_button("Parts and stock").pressed.emit()
	await wait_frames(6)
	var parts = panel.find_children("*", "Tree", true, false)[0]
	var rows = parts.get_root().get_children()
	await table_click(parts, parts.get_item_area_rect(rows[0], 0).get_center())
	await table_click(parts, parts.get_item_area_rect(rows[2], 0).get_center(), true)
	verify(await choose_menu("Actions ▾", "Add 1 each"), "add 1 to selected parts")
	verify(rows[0].get_text(3) == "1" and rows[2].get_text(3) == "1" and rows[1].get_text(3) == "", "only picked lines added")
	verify(await choose_menu("Actions ▾", "Buy 1 each"), "group purchase")
	var popup = root.find_children("*", "ConfirmationDialog", true, false).filter(func(d): return d.visible)
	verify(popup.size() == 1, "group purchase confirmation")
	if popup:
		popup[0].confirmed.emit()
		popup[0].hide()
		await create_timer(0.5).timeout
		verify(rows[0].get_text(2) == "1" and rows[2].get_text(2) == "1" and rows[1].get_text(2) == "0", "group purchase changes two selected categories")
		verify(rows[0].get_text(3) == "1" and rows[2].get_text(3) == "1", "keeps draft order")
	await key(KEY_X, true)
	await key(KEY_U)
	await wait_frames(8)
	var auction = panel_named("Auction")
	var grid = auction.find_children("*", "Tree", true, false)[0]
	var lots = grid.get_root().get_children()
	await table_click(grid, grid.get_item_area_rect(lots[0], 0).get_center())
	await table_click(grid, grid.get_item_area_rect(lots[2], 0).get_center(), true)
	var inspect = auction.find_children("*", "Button", true, false).filter(func(b): return b.is_visible_in_tree() and b.text.begins_with("Inspect selected (2)"))
	verify(inspect.size() == 1, "two lot inspection")
	if inspect:
		inspect[0].pressed.emit()
		await wait_frames(8)
		verify(not inspect[0].is_visible_in_tree(), "both inspections finished")
	await key(KEY_X, true)
	await key(KEY_H)
	visible_button("People you can hire").pressed.emit()
	await wait_frames(5)
	var staff = panel_named("Staff").find_children("*", "Tree", true, false)[0]
	var applicants = staff.get_root().get_children()
	var ids = applicants.map(func(r): return r.get_metadata(0))
	await table_click(staff, staff.get_item_area_rect(applicants[0], 0).get_center())
	await table_click(staff, staff.get_item_area_rect(applicants[2], 0).get_center(), true)
	var hire = visible_button("Hire selected (2)…")
	verify(hire != null, "two selected hires")
	if hire:
		hire.pressed.emit()
		await wait_frames(4)
		var dialogs = root.find_children("*", "ConfirmationDialog", true, false).filter(func(d): return d.visible)
		verify(dialogs.size() == 1, "confirm payroll")
		if dialogs:
			dialogs[0].confirmed.emit()
			dialogs[0].hide()
			await create_timer(0.5).timeout
			var remaining = staff.get_root().get_children().map(func(r): return r.get_metadata(0))
			verify(remaining.size() == ids.size() - 2 and ids[0] not in remaining and ids[2] not in remaining and ids[1] in remaining, "only selected applicants hired")

func run():
	if not OS.get_user_data_dir().replace("\\", "/").contains("/build/ui-audit/"):
		push_error("Run with isolated APPDATA under build/ui-audit.")
		quit(1)
		return
	var config = ConfigFile.new()
	if "--preview=shop" in OS.get_cmdline_user_args():
		config.set_value("columns", "cars", PackedStringArray(["Car", "Auto dealer sale", "Auto price cut", "Staff minimum"]))
		config.set_value("columns", "repairs", PackedStringArray(["Car", "Status", "Mechanic", "Line"]))
	config.set_value("widths:desk-transactions", "Car%20or%20payment", 370)
	config.set_value("widths:desk-days", "Day", 240)
	config.set_value("widths:store-loans", "Buyer", 310)
	config.set_value("widths:comebacks", "Incident", 660)
	config.save("user://columns.cfg")
	root.content_scale_aspect = Window.CONTENT_SCALE_ASPECT_IGNORE
	if "--preview=shop" in OS.get_cmdline_user_args() or "--audit-bulk" in OS.get_cmdline_user_args():
		if "--audit-bulk" in OS.get_cmdline_user_args():
			await audit_bulk()
		else:
			await audit_shop()
		print("CHECKS ", checks, " failures ", failures)
		current_scene.queue_free()
		await create_timer(0.1).timeout
		quit(0 if failures == 0 else 1)
		return
	change_scene_to_file("res://scenes/FrontEnd.tscn")
	await wait_frames(12)
	verify(root.find_children("*", "Label", true, false).any(func(l): return l.is_visible_in_tree() and l.text.contains("Playtest Build ") and l.text.contains("Save v")), "FrontEnd shows build and save version")
	root.content_scale_factor = 1.2
	for group in ["New Game", "Load Game", "Settings", "Scenarios"]:
		verify(visible_button(group) != null, group)
		for button in root.find_children("*", "Button", true, false):
			if button.text == group:
				button.pressed.emit()
				await wait_frames(8)
				check_edges()
				if group == "New Game":
					var tut_boxes = root.find_children("*", "CheckBox", true, false).filter(func(c): return c.is_visible_in_tree() and c.text.contains("Enable guided tutorial"))
					verify(tut_boxes.size() == 1 and tut_boxes[0].button_pressed, "New Game has guided tutorial checkbox enabled by default")
				for sc in root.find_children("*", "ScrollContainer", true, false):
					if sc.get_child_count(): verify(sc.get_child(0).get_combined_minimum_size().x <= sc.size.x, group)
				break
	root.content_scale_factor = 1.0
	var scenario = root.find_children("*", "OptionButton", true, false).filter(func(o): return o.is_visible_in_tree())[0]
	scenario.select(2)
	scenario.item_selected.emit(2)
	var start = visible_button("Play Regional Auto Center")
	verify(start != null, "choose Regional")
	var seed_box = root.find_children("*", "LineEdit", true, false).filter(func(e): return e.placeholder_text.begins_with("World seed"))[0]
	seed_box.text = "invalid"
	start.pressed.emit()
	await wait_frames(4)
	verify(current_scene.scene_file_path.ends_with("FrontEnd.tscn"), "reject invalid seed")
	seed_box.text = "17"
	start.pressed.emit()
	await wait_frames(45)
	verify(current_scene.scene_file_path.ends_with("Main.tscn"), "start career")
	# Headless Godot defaults to a square display. Match the logical canvas for
	# 16:9 at 100%, 120% and 80%, ultrawide at 100%, then restore normal size.
	var checked_policy_tab = false
	for display in [[1600, 1.0], [1600, 1.2], [1600, 0.8], [2150, 1.0], [1600, 1.0]]:
		root.content_scale_size = Vector2i(display[0], 900)
		root.content_scale_factor = display[1]
		await wait_frames(12)
		check_edges()
		print("SCREEN ", root.get_visible_rect())
		var opened = 0
		for grip in root.find_children("ResizeGrip", "Control", true, false):
			if not grip.is_visible_in_tree(): continue
			opened += 1
			var col = grip.get_parent()
			var title = col.get_child(0).get_child(0).text
			await inspect_panel(col, "initial")
			for tabs in col.find_children("*", "TabContainer", true, false):
				for i in tabs.get_tab_count():
					tabs.current_tab = i
					await inspect_panel(col, tabs.get_tab_title(i))
					await inspect_narrow(col, tabs.get_tab_title(i))
					if title == "Analytics & Reports":
						for t in tabs.find_children("*", "Tree", true, false):
							if t.is_visible_in_tree() and t.get_root() and t.get_root().get_first_child():
								t.get_root().get_first_child().select(0)
								t.item_selected.emit()
								verify(t.get_selected() != null, t.get_column_title(0))
						await inspect_panel(col, tabs.get_tab_title(i) + " selected")
				tabs.current_tab = 0
			if display == [1600, 1.0] and title == "Dealership Desk":
				var desk_labels = col.find_children("*", "Label", true, false).filter(func(l): return l.is_visible_in_tree())
				for kpi in ["Cash", "Cars on sale", "Shoppers on lot", "Sold today"]:
					verify(desk_labels.any(func(l): return l.text == kpi), "desk KPI card " + kpi)
				var desk_tree = col.find_children("*", "Tree", true, false)[0]
				if desk_tree.is_visible_in_tree() and desk_tree.get_root() and desk_tree.get_root().get_first_child():
					desk_tree.get_root().get_first_child().select(0)
					desk_tree.item_selected.emit()
					await wait_frames(3)
					verify(col.find_children("*", "Label", true, false).any(func(l): return l.is_visible_in_tree() and l.text in ["URGENT", "ACTION NEEDED", "REVIEW"]), "desk urgency badge visible")
				var desk_tabs = col.find_children("*", "TabContainer", true, false)[0]
				desk_tabs.current_tab = 1
				await wait_frames(4)
				var vsplits = col.find_children("*", "VSplitContainer", true, false).filter(func(v): return v.is_visible_in_tree())
				verify(vsplits.size() == 1, "desk trading history vertical split")
				if vsplits.size() == 1:
					var vs = vsplits[0]
					var prev_v = vs.split_offsets
					vs.split_offsets = PackedInt32Array([-180])
					await inspect_panel(col, "desk vertical split resized")
					vs.split_offsets = prev_v
				desk_tabs.current_tab = 0
				await wait_frames(4)
			if display == [1600, 1.0] and title in ["Your cars", "Auction", "Repairs", "Factory orders and franchises", "Staff"]:
				var grid = col.find_children("*", "Tree", true, false)[0]
				if grid.is_visible_in_tree() and grid.get_root():
					var total = grid.get_root().get_child_count()
					for n in [0, total >> 1, total - 1]:
						if n < 0 or n >= total: continue
						var row = grid.get_root().get_child(n)
						row.select(0)
						grid.item_selected.emit()
						await inspect_panel(col, "row " + str(n))
					for b in col.find_children("*", "Button", true, false):
						if b.is_visible_in_tree() and b.text.begins_with("\u25b8"):
							b.pressed.emit()
							await inspect_panel(col, b.text)
					if title == "Your cars":
						var car_split = col.find_children("*", "HSplitContainer", true, false)[0]
						var previous_offsets = car_split.split_offsets
						car_split.split_offsets = PackedInt32Array([-1])
						for index in total:
							grid.get_root().get_child(index).select(0)
							grid.item_selected.emit()
							await create_timer(0.25).timeout
							await inspect_panel(col, "expanded details " + str(index))
						car_split.split_offsets = previous_offsets
					grid.grab_focus()
					await key(KEY_A, true)
					await inspect_panel(col, "bulk")
					if title == "Factory orders and franchises":
						var quantities = col.find_children("*", "SpinBox", true, false).filter(func(q): return q.is_visible_in_tree())
						if quantities and total > 1:
							quantities[0].value = 2
							await wait_frames(4)
							verify(grid.get_root().get_children().all(func(row): return row.get_text(4) == "2"), "factory group quantity applies to all visible trims")
							quantities[0].value = 0
							await wait_frames(4)
							verify(grid.get_root().get_children().all(func(row): return row.get_text(4) == ""), "factory group clear removes every quantity")
					if title == "Auction":
						var submit = visible_button("Bid on eligible cars")
						var fields = col.find_children("*", "SpinBox", true, false)
						var budget = fields.filter(func(f): return f.tooltip_text.begins_with("Total for this batch"))
						var wins = fields.filter(func(f): return f.tooltip_text.begins_with("Stop after this many"))
						var gross = fields.filter(func(f): return f.tooltip_text.begins_with("Retail guide minus"))
						verify(submit != null and budget.size() == 1 and wins.size() == 1 and gross.size() == 1, "batch purchase limits")
						if submit and budget and wins and gross:
							budget[0].value = 1
							await wait_frames(4)
							verify(submit.disabled, "block budget below buyer fee")
							budget[0].value = 0
							gross[0].value = 100000000
							await wait_frames(4)
							verify(submit.disabled, "block impossible gross target")
							gross[0].value = 0
							wins[0].value = 1
							await wait_frames(4)
							verify(not submit.disabled and col.find_children("*", "Label", true, false).any(func(l): return l.text.begins_with("Up to 1 win and")), "preview one affordable purchase")
							wins[0].value = 0
							var titles = col.find_children("*", "Label", true, false).filter(func(l): return l.text.contains(" picked · ") and l.text.ends_with(" skipped"))
							verify(titles.size() == 1, "auction review counts")
							if titles.size() == 1:
								var counts = titles[0]
								for cap in [500, 1000, 2000, 4000, 8000, 16000, 32000]:
									budget[0].value = cap
									await wait_frames(3)
									if not submit.disabled and not counts.text.ends_with("· 0 skipped"): break
								var original = counts.text
								verify(not submit.disabled and not original.ends_with("· 0 skipped"), "mixed batch for review")
								verify(await review_auction_group("Keep eligible"), "pick eligible group")
								verify(counts.text.ends_with("· 0 skipped") and not submit.disabled, "eligible group can bid")
								verify(await review_auction_group("Restore original picks") and counts.text == original, "restore auction picks")
								verify(await review_auction_group("Pick "), "select a skip reason")
								verify(submit.disabled and counts.text.contains("· 0 eligible") and grid.get_root().get_child_count() == total, "review skips without spending")
								verify(await review_auction_group("Restore original picks") and counts.text == original, "restore after skip review")
								budget[0].value = 0
						var inspect_many = col.find_children("*", "Button", true, false).filter(func(b): return b.is_visible_in_tree() and b.text.begins_with("Inspect selected ("))
						verify(inspect_many.size() == 1, "auction details offer inspection for selected lots")
						if inspect_many and not inspect_many[0].disabled:
							inspect_many[0].pressed.emit()
							await wait_frames(5)
							var costs = root.find_children("*", "ConfirmationDialog", true, false).filter(func(d): return d.visible and d.dialog_text.begins_with("Inspect "))
							verify(costs.size() == 1, "large inspection requires confirmation from details")
							if costs:
								costs[0].canceled.emit()
								costs[0].hide()
								await wait_frames(4)
								verify(inspect_many[0].is_visible_in_tree(), "canceled inspection preserves targets")
						var auction_search = col.find_children("*", "LineEdit", true, false).filter(func(e): return e.placeholder_text == "Find a car")[0]
						auction_search.text = "not_a_listed_auction_vehicle"
						auction_search.text_changed.emit(auction_search.text)
						await inspect_panel(col, "empty auction search")
						verify(grid.get_root().get_child_count() == 0 and not submit.is_visible_in_tree(), "empty search clears batch picks")
						verify(col.find_children("*", "Label", true, false).any(func(l): return l.is_visible_in_tree() and l.text.begins_with("No lots match")), "no hidden auction target")
						verify(not col.find_children("*", "Button", true, false).any(func(b): return b.is_visible_in_tree() and (b.text.begins_with("Inspect:") or b.text == "Bid live")), "empty search hides bidding controls")
						auction_search.text = ""
						auction_search.text_changed.emit("")
						await wait_frames(5)
						verify(grid.get_root().get_child_count() == total, "clear auction search restores lots")
			if title == "Money":
				var topics = col.find_children("*", "Tree", true, false)[0]
				for item in topics.get_root().get_children():
					item.select(0)
					await inspect_panel(col, item.get_text(0))
					await inspect_narrow(col, item.get_text(0))
				topics.get_root().get_first_child().select(0)
			if title == "Store policies" and not checked_policy_tab:
				checked_policy_tab = true
				verify(col.find_children("*", "Button", true, false).any(func(b): return b.is_visible_in_tree() and b.text == "Selling" and b.button_pressed), "store policies opens with Selling tab highlighted")
			for button in col.find_children("*", "Button", true, false):
				if not button.is_visible_in_tree(): continue
				if (title == "Store policies" and button.button_group) or button.text in ["Parts and stock", "Car prices", "Show database", "Hide database"]:
					button.emit_signal("pressed")
					await inspect_panel(col, button.text)
					await inspect_narrow(col, button.text)
					if button.text == "Parts and stock":
						var panels = col.find_children("*", "Button", true, false).filter(func(b): return b.text.ends_with("Automatic parts orders"))
						verify(panels.size() == 1, "automatic order settings")
						if panels.size() == 1:
							panels[0].pressed.emit()
							await wait_frames(4)
							var target = col.find_child("StockTarget", true, false)
							var budget = col.find_child("RestockBudget", true, false)
							var reserve = col.find_child("RestockReserve", true, false)
							var enable = visible_button("Enable automatic orders")
							verify(enable != null and enable.disabled and target.value == 0, "automatic orders default off")
							verify(col.find_children("*", "Label", true, false).any(func(l): return l.is_visible_in_tree() and l.text.begins_with("Last 7 days") and l.text.contains("shortages")), "kit demand and shortages shown")
							var peak = visible_button("Use peak daily demand")
							verify(peak != null and peak.disabled, "no peak target before kit requests")
							target.value = 3
							budget.value = 700
							reserve.value = 3000
							await wait_frames(4)
							verify(not enable.disabled and target.value == 3 and budget.value == 700 and reserve.value == 3000, "custom parts limits")
							enable.pressed.emit()
							await inspect_panel(col, "automatic orders enabled")
							var stop = visible_button("Stop automatic orders")
							verify(stop != null and not target.editable, "stop before editing parts rule")
							if stop: stop.pressed.emit()
							target.value = 0
							panels[0].pressed.emit()
					if title == "Store policies" and button.text == "Repairs":
						var minimum = col.find_child("RepairMinimumBudget", true, false)
						var other_band = col.find_child("RepairMinimumRetail", true, false)
						var reviews = col.find_children("*", "CheckBox", true, false).filter(func(c): return c.is_visible_in_tree() and c.text.begins_with("Ask if repair advantage"))
						verify(reviews.size() == 3 and minimum != null and other_band != null, "three repair advantage controls")
						if reviews.size() == 3 and minimum and other_band:
							verify(reviews.all(func(c): return not c.button_pressed), "repair review starts off")
							minimum.value = 375
							reviews[0].button_pressed = true
							await inspect_panel(col, "budget repair advantage enabled")
							verify(reviews[0].button_pressed and minimum.value == 375 and not reviews[1].button_pressed and other_band.value == 0, "independent repair limits")
							reviews[0].button_pressed = false
							await wait_frames(5)
							verify(not reviews[0].button_pressed and minimum.value == 375, "disabled repair review remembers amount")
							minimum.value = 0
					if title == "Store policies" and button.text == "Selling":
						var toggle = visible_button("Automatically lower prices on aging used cars")
						var sections = col.find_children("*", "Button", true, false).filter(func(b): return b.text.ends_with("Markdown schedule and profit protection"))
						verify(toggle != null and not toggle.button_pressed and sections.size() == 1, "markdowns start disabled")
						if toggle and sections.size() == 1:
							sections[0].pressed.emit()
							toggle.button_pressed = true
							await inspect_panel(col, "markdowns enabled")
							verify(col.find_children("*", "Label", true, false).any(func(l): return l.is_visible_in_tree() and l.text.begins_with("Next midnight")), "markdown preview")
							toggle.button_pressed = false
							sections[0].pressed.emit()
			if title == "World Wiki":
				var picker = col.find_children("*", "OptionButton", true, false)[0]
				for i in picker.item_count:
					picker.select(i)
					picker.item_selected.emit(i)
					await inspect_panel(col, picker.text)
			if title == "Staff":
				for label in ["People you can hire", "Your employees"]:
					var staff_tab = col.find_children("*", "Button", true, false).filter(func(b): return b.is_visible_in_tree() and b.text == label)[0]
					staff_tab.pressed.emit()
					await inspect_panel(col, label)
					await inspect_narrow(col, label)
			await inspect_narrow(col, title)
		verify(opened == 16, "all windows open")
	await exercise()
	print("CHECKS ", checks, " failures ", failures)
	current_scene.queue_free()
	await create_timer(0.1).timeout
	quit(0 if failures == 0 else 1)
