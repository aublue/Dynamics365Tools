<?xml version="1.0" encoding="utf-8" ?>
<!-- SPDX-License-Identifier: MIT -->
<manifest>
  <control
    namespace="%%Namespace%%"
    constructor="%%Name%%"
    version="1.0.0"
    display-name-key="%%Name%%_Display_Key"
    description-key="%%Name%%_Desc_Key"
    control-type="standard"
  >
    <!-- The text. Bound to a single line of text column. -->
    <property
      name="value"
      display-name-key="%%Name%%_Value_Display_Key"
      description-key="%%Name%%_Value_Desc_Key"
      of-type="SingleLine.Text"
      usage="bound"
      required="true"
    />
    <resources>
      <code path="index.ts" order="1" />
      <resx path="strings/%%Name%%.1033.resx" version="1.0.0" />
      <resx path="strings/%%Name%%.1031.resx" version="1.0.0" />
    </resources>
  </control>
</manifest>
